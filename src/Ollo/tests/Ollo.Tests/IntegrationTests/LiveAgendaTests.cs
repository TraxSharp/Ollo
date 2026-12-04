using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Ollo.Tests.IntegrationTests;

/// <summary>
/// The live agenda through the live endpoints, with the fake model answering: lines are heard without audio (as the
/// engine adds them once decoded), each tick asks, and the agenda comes back in every live answer.
/// </summary>
[TestFixture]
public class LiveAgendaTests
{
    private LiveHost? _host;

    private LiveHost Host => _host ?? throw new InvalidOperationException("Not started.");

    [TearDown]
    public async ValueTask Stop()
    {
        if (_host is not null)
            await _host.DisposeAsync().ConfigureAwait(false);
        _host = null;
    }

    private async Task<(string Id, Ollo.Live.LiveSession Session)> Recording(bool decisionModel = true, Func<string, string, JsonObject?>? answers = null)
    {
        _host = new LiveHost(decisionModel);
        Host.Model.DecideWith = (state, key, _) => answers?.Invoke(state, key) ?? No(key);
        await Host.Health().ConfigureAwait(false);
        return await Host.Record().ConfigureAwait(false);
    }

    [Test]
    public async Task AQuestionRaised_ThenAnswered_MovesDown_AndLeavesNotDiscussed()
    {
        var (id, session) = await Recording(answers: (state, key) => key switch
        {
            "QuestionOpen" when state.Contains("budget?", StringComparison.Ordinal) => Yes(0.9),
            "QuestionFate" when state.Contains("fifty thousand", StringComparison.Ordinal) => Pick("Answered"),
            "QuestionFate" => Pick("StillOpen"),
            _ => null,
        }).ConfigureAwait(false);

        var at = LiveHost.Say(session, 0, ("Call", "Hello there."), ("You", "Let's start."), ("Call", "What is the budget?"));
        var raised = await Host.Until(id, a => a.GetProperty("questions").GetArrayLength() == 1).ConfigureAwait(false);
        Assert.That(raised.GetProperty("questions")[0].GetProperty("status").GetString(), Is.EqualTo("Open"));
        Assert.That(raised.GetProperty("notDiscussed").EnumerateArray().Select(i => i.GetProperty("kind").GetString()), Does.Contain("question"));

        LiveHost.Say(session, at, ("You", "Good question."), ("You", "It is fifty thousand."), ("Call", "Great."));
        var answered = await Host.Until(id, a => string.Equals(a.GetProperty("questions")[0].GetProperty("status").GetString(), "Answered", StringComparison.Ordinal)).ConfigureAwait(false);

        Assert.That(answered.GetProperty("questions")[0].GetProperty("statusAt").GetDouble(), Is.EqualTo(at));
        Assert.That(answered.GetProperty("notDiscussed").GetArrayLength(), Is.Zero);
    }

    [Test]
    public async Task ABriefItem_TicksOff_ARecallCardAndAReversalCardAppear()
    {
        _host = new LiveHost();
        var project = await Host.ProjectWithAMeeting("Platform").ConfigureAwait(false);
        Host.Model.DecideWith = (state, key, _) => key switch
        {
            "ItemStatus" when state.Contains("sent the notes", StringComparison.Ordinal) => Pick("Done"),
            "ItemStatus" => Pick("NotMentioned"),
            "RefersToEarlier" when state.Contains("last week", StringComparison.Ordinal) => Yes(0.9),
            "DecisionSettled" when state.Contains("not ship", StringComparison.Ordinal) => Yes(0.9),
            "Reverses" => Yes(0.9),
            _ => No(key),
        };
        var (id, session) = await Host.Record().ConfigureAwait(false);
        Assert.That((await Host.Set(id, new { projectKey = project }).ConfigureAwait(false)).Status, Is.EqualTo(200));

        var at = LiveHost.Say(session, 0, ("You", "Quick update."), ("You", "I sent the notes yesterday."), ("Call", "Thanks."));
        var ticked = await Host.Until(id, a => a.GetProperty("brief").EnumerateArray().Any(b => string.Equals(b.GetProperty("status").GetString(), "Done", StringComparison.Ordinal))).ConfigureAwait(false);
        Assert.That(ticked.GetProperty("brief")[0].GetProperty("text").GetString(), Is.EqualTo("Send the notes"));
        Assert.That(ticked.GetProperty("notDiscussed").GetArrayLength(), Is.Zero, "the only Brief item was talked about");

        at = LiveHost.Say(session, at, ("Call", "Like we said last week,"), ("Call", "the notes went out."), ("You", "Right."));
        var recalled = await Host.Until(id, a => a.GetProperty("recalls").EnumerateArray().Any(r => string.Equals(r.GetProperty("kind").GetString(), "recall", StringComparison.Ordinal))).ConfigureAwait(false);
        var card = recalled.GetProperty("recalls").EnumerateArray().First(r => string.Equals(r.GetProperty("kind").GetString(), "recall", StringComparison.Ordinal));
        Assert.That(card.GetProperty("text").GetString(), Is.EqualTo("You: Send the notes"));
        Assert.That(card.GetProperty("from").GetProperty("title").GetString(), Is.EqualTo("Platform"));

        LiveHost.Say(session, at, ("Call", "Actually,"), ("Call", "we will not ship it this month."), ("You", "Agreed."));
        var reversed = await Host.Until(id, a => a.GetProperty("recalls").EnumerateArray().Any(r => string.Equals(r.GetProperty("kind").GetString(), "reversal", StringComparison.Ordinal))).ConfigureAwait(false);
        var change = reversed.GetProperty("recalls").EnumerateArray().First(r => string.Equals(r.GetProperty("kind").GetString(), "reversal", StringComparison.Ordinal));
        Assert.That(change.GetProperty("text").GetString(), Is.EqualTo("Ship it"));
        Assert.That(reversed.GetProperty("decisions").GetArrayLength(), Is.EqualTo(1));
    }

    [Test]
    public async Task PickingAProjectAndAType_ShowsTheBriefAndTheSections_BeforeAnyoneSpeaks()
    {
        _host = new LiveHost();
        var project = await Host.ProjectWithAMeeting("Platform").ConfigureAwait(false);
        var (id, _) = await Host.Record().ConfigureAwait(false);

        var (status, set) = await Host.Set(id, new { projectKey = project, meetingType = "standup" }).ConfigureAwait(false);

        Assert.That(status, Is.EqualTo(200));
        var agenda = set.GetProperty("agenda");
        Assert.That(agenda.GetProperty("brief").EnumerateArray().Select(b => b.GetProperty("text").GetString()), Is.EqualTo(new[] { "Send the notes" }));
        Assert.That(agenda.GetProperty("sections").GetArrayLength(), Is.EqualTo(3));
        Assert.That(agenda.GetProperty("notDiscussed").GetArrayLength(), Is.EqualTo(1));
    }

    [Test]
    public async Task AStandupBlocker_CollectsUnderBlockers()
    {
        var (id, session) = await Recording(answers: (state, key) =>
            string.Equals(key, "SaysForSection", StringComparison.Ordinal) && state.Contains("\"Blockers\"", StringComparison.Ordinal) && state.Contains("blocked", StringComparison.Ordinal) ? Yes(0.9) : null
        ).ConfigureAwait(false);
        var (status, set) = await Host.Set(id, new { meetingType = "standup" }).ConfigureAwait(false);
        Assert.That(status, Is.EqualTo(200));
        Assert.That(set.GetProperty("agenda").GetProperty("meetingType").GetString(), Is.EqualTo("standup"));

        LiveHost.Say(session, 0, ("Call", "Yesterday I fixed the login."), ("Call", "Today the reports."), ("Call", "I'm blocked on the database migration."));
        var agenda = await Host.Until(id, a => a.GetProperty("sections").EnumerateArray().Any(s => s.GetProperty("items").GetArrayLength() > 0)).ConfigureAwait(false);

        var sections = agenda.GetProperty("sections").EnumerateArray().ToDictionary(s => s.GetProperty("name").GetString() ?? "", s => s.GetProperty("items").GetArrayLength(), StringComparer.Ordinal);
        Assert.That(sections, Is.EqualTo(new Dictionary<string, int>(StringComparer.Ordinal) { ["Yesterday"] = 0, ["Today"] = 0, ["Blockers"] = 1 }));
    }

    [Test]
    public async Task ATaskTakenOn_SaysWhoTookItOn()
    {
        var (id, session) = await Recording(answers: (state, key) => key switch
        {
            "ActionAgreed" when state.Contains("write the spec.", StringComparison.Ordinal) => Yes(0.9),
            "ActionOwner" => Pick("You", 0.8),
            _ => null,
        }).ConfigureAwait(false);

        LiveHost.Say(session, 0, ("Call", "Who writes the spec?"), ("You", "I'll write the spec."), ("Call", "Thanks."));
        var agenda = await Host.Until(id, a => a.GetProperty("actions").GetArrayLength() == 1 && !string.Equals(a.GetProperty("actions")[0].GetProperty("status").GetString(), "Pending", StringComparison.Ordinal)).ConfigureAwait(false);

        Assert.That(agenda.GetProperty("actions")[0].GetProperty("status").GetString(), Is.EqualTo("You"));
    }

    [Test]
    public async Task ADismissedItem_Goes_AndIsRecordedWithItsDecision()
    {
        var (id, session) = await Recording(answers: (state, key) => string.Equals(key, "DecisionSettled", StringComparison.Ordinal) && state.Contains("Ship", StringComparison.Ordinal) ? Yes(0.9) : null).ConfigureAwait(false);
        LiveHost.Say(session, 0, ("Call", "So."), ("Call", "Ship on Friday."), ("You", "Yes."));
        var found = await Host.Until(id, a => a.GetProperty("decisions").GetArrayLength() == 1).ConfigureAwait(false);
        var item = found.GetProperty("decisions")[0].GetProperty("id").GetString();

        var (status, answer) = await Host.Send($"/live/{id}/agenda/{item}?keep=false").ConfigureAwait(false);

        Assert.That(status, Is.EqualTo(200));
        Assert.That(answer.GetProperty("agenda").GetProperty("decisions").GetArrayLength(), Is.Zero);
        Assert.That(answer.GetProperty("flags").GetArrayLength(), Is.EqualTo(1), "the flag itself stays");
        var labels = await Host.Strings("SELECT input FROM metadata WHERE name LIKE '%LabelLiveItem%'").ConfigureAwait(false);
        Assert.That(labels, Has.Count.EqualTo(1));
        using var label = JsonDocument.Parse(labels[0]);
        var fields = label.RootElement.EnumerateObject().ToDictionary(p => p.Name.ToLowerInvariant(), p => p.Value.Clone(), StringComparer.Ordinal);
        Assert.That(fields["keep"].GetBoolean(), Is.False);
        Assert.That(fields["kind"].GetString(), Is.EqualTo("decision"));
        Assert.That(
            await Host.Count($"SELECT count(*) FROM decision WHERE metadata_id = {fields["run"].GetInt64().ToString(System.Globalization.CultureInfo.InvariantCulture)}").ConfigureAwait(false),
            Is.EqualTo(3),
            "the label names the TagLive run whose three answers made the item"
        );
        Assert.That((await Host.Send($"/live/{id}/agenda/x99?keep=true").ConfigureAwait(false)).Status, Is.EqualTo(404));
    }

    [Test]
    public async Task CatchMeUp_ShowsARecap()
    {
        var (id, session) = await Recording().ConfigureAwait(false);
        Host.Model.Recap = "They agreed to ship on Friday.";
        LiveHost.Say(session, 0, ("Call", "Ship on Friday?"), ("You", "Yes."));

        var (status, _) = await Host.Send($"/live/{id}/catch-up").ConfigureAwait(false);
        var agenda = await Host.Until(id, a => a.GetProperty("catchUp").ValueKind == JsonValueKind.Object && !a.GetProperty("catchUp").GetProperty("pending").GetBoolean()).ConfigureAwait(false);

        Assert.That(status, Is.EqualTo(200));
        Assert.That(agenda.GetProperty("catchUp").GetProperty("recap").GetString(), Is.EqualTo("They agreed to ship on Friday."));
        Assert.That(agenda.GetProperty("catchUp").GetProperty("to").GetDouble(), Is.EqualTo(10));
    }

    [Test]
    public async Task WithTheAgendaOff_OnlyTagLiveIsAsked()
    {
        var (id, session) = await Recording(answers: (_, key) => string.Equals(key, "QuestionOpen", StringComparison.Ordinal) ? Yes(0.9) : null).ConfigureAwait(false);
        var (_, set) = await Host.Set(id, new { on = false, meetingType = "standup" }).ConfigureAwait(false);
        Assert.That(set.GetProperty("agenda").GetProperty("on").GetBoolean(), Is.False);

        LiveHost.Say(session, 0, ("Call", "One?"), ("Call", "Two?"), ("Call", "Three?"));
        await Host.Until(id, _ => Host.Model.Decisions.Count > 0).ConfigureAwait(false);
        LiveHost.Say(session, 15, ("Call", "Four?"), ("Call", "Five?"), ("Call", "Six?"));
        await Host.Until(id, _ => Host.Model.Decisions.Count > 1).ConfigureAwait(false);

        Assert.That(Host.Model.Decisions.SelectMany(d => d.Questions).Distinct(StringComparer.Ordinal), Is.EquivalentTo(new[] { "DecisionSettled", "ActionAgreed", "QuestionOpen" }));
        var agenda = await Host.Agenda(id).ConfigureAwait(false);
        Assert.That(agenda.GetProperty("questions").GetArrayLength(), Is.Zero);
        Assert.That(agenda.GetProperty("talk").ValueKind, Is.EqualTo(JsonValueKind.Null));
    }

    [Test]
    public async Task WithADecisionModel_TagLiveAndRecall_ShareOneRequest()
    {
        _host = new LiveHost();
        var project = await Host.ProjectWithAMeeting("Platform").ConfigureAwait(false);
        Host.Model.DecideWith = (_, key, _) => No(key);
        var (id, session) = await Host.Record().ConfigureAwait(false);
        await Host.Set(id, new { projectKey = project, meetingType = "standup" }).ConfigureAwait(false);
        while (Host.Model.Decisions.TryDequeue(out _))
        {
            // Only this tick's requests are looked at.
        }

        LiveHost.Say(session, 0, ("Call", "Hello."), ("You", "Hi."), ("Call", "Let's go."));
        await Host.Until(id, _ => Host.Model.Decisions.Count >= 5).ConfigureAwait(false);

        var requests = Host.Model.Decisions.ToList();
        Assert.That(requests.Single(r => r.Questions.Contains("DecisionSettled")).Questions, Is.EquivalentTo(new[] { "DecisionSettled", "ActionAgreed", "QuestionOpen", "RefersToEarlier" }), "same window, same request");
        Assert.That(requests.Count(r => r.Questions is ["ItemStatus"]), Is.EqualTo(1), "the Brief's one item");
        Assert.That(requests.Count(r => r.Questions is ["SaysForSection"]), Is.EqualTo(3), "a Standup's three sections, each its own state");
    }

    [Test]
    public async Task WithTheChatModel_ATicksChecks_GoInOneRequest()
    {
        var (id, session) = await Recording(decisionModel: false).ConfigureAwait(false);
        await Host.Set(id, new { meetingType = "standup" }).ConfigureAwait(false);

        LiveHost.Say(session, 0, ("Call", "Hello."), ("You", "Hi."), ("Call", "Let's go."));
        await Host.Until(id, _ => !Host.Model.ChatDecisions.IsEmpty).ConfigureAwait(false);
        await Task.Delay(1500).ConfigureAwait(false);

        var first = Host.Model.ChatDecisions.First();
        Assert.That(Host.Model.ChatDecisions, Has.Count.EqualTo(1), "one tick, one request");
        Assert.That(first.Questions, Has.Length.EqualTo(6), "TagLive's three and the three sections");
        Assert.That(first.Questions.Count(q => q.EndsWith(".DecisionSettled", StringComparison.Ordinal)), Is.EqualTo(1));
        Assert.That(first.Questions.Count(q => q.EndsWith(".SaysForSection", StringComparison.Ordinal)), Is.EqualTo(3));
    }

    [Test]
    public async Task WithTheChatModel_ALaterTick_ReadsTheMeetingSoFar_OnceARequest()
    {
        var (id, session) = await Recording(decisionModel: false, answers: (state, key) =>
            key.EndsWith("QuestionOpen", StringComparison.Ordinal) && state.Contains("budget?", StringComparison.Ordinal) ? Yes(0.9) : null).ConfigureAwait(false);

        var at = LiveHost.Say(session, 0, ("Call", "Hello there."), ("You", "Let's start."), ("Call", "What is the budget?"));
        await Host.Until(id, a => a.GetProperty("questions").GetArrayLength() == 1).ConfigureAwait(false);
        LiveHost.Say(session, at, ("You", "Let me look."), ("You", "Still looking."), ("Call", "Sure."));
        await Host.Until(id, _ => Host.Model.ChatDecisions.Any(d => d.State.Contains("Open questions", StringComparison.Ordinal))).ConfigureAwait(false);

        var later = Host.Model.ChatDecisions.First(d => d.State.Contains("Open questions", StringComparison.Ordinal)).State;
        Assert.That(later.Split("meetingSoFar").Length - 1, Is.EqualTo(1), "written once, beside the states");
        Assert.That(later, Does.Contain("What is the budget?"));
        Assert.That(Host.Model.ChatDecisions.First().State, Does.Not.Contain("meetingSoFar"), "nothing so far before the first tick");
    }

    [Test]
    public async Task WithADecisionModel_TheMeetingSoFar_IsNotSent()
    {
        var (id, session) = await Recording(answers: (state, key) =>
            string.Equals(key, "QuestionOpen", StringComparison.Ordinal) && state.Contains("budget?", StringComparison.Ordinal) ? Yes(0.9) : null).ConfigureAwait(false);

        var at = LiveHost.Say(session, 0, ("Call", "Hello there."), ("You", "Let's start."), ("Call", "What is the budget?"));
        await Host.Until(id, a => a.GetProperty("questions").GetArrayLength() == 1).ConfigureAwait(false);
        LiveHost.Say(session, at, ("You", "Let me look."), ("You", "Still looking."), ("Call", "Sure."));
        await Host.Until(id, _ => Host.Model.Decisions.Any(d => d.Questions.Contains("QuestionFate"))).ConfigureAwait(false);

        Assert.That(Host.Model.Decisions.Where(d => d.State.Contains("meetingSoFar", StringComparison.Ordinal)), Is.Empty);
    }

    [TestCase("{\"on\": \"yes\"}", TestName = "An agenda setting that isn't true or false is refused")]
    [TestCase("{\"projectKey\": \"../x\"}", TestName = "A project key out of shape is refused")]
    [TestCase("{\"endsAt\": \"soon\"}", TestName = "An end that isn't a time is refused")]
    [TestCase("{\"event\": {\"title\": \"Sync\"}}", TestName = "An event without attendees is refused")]
    [TestCase("{\"event\": {\"title\": \"Sync\", \"attendees\": [1]}}", TestName = "An attendee that isn't a name is refused")]
    [TestCase("[1]", TestName = "An agenda body that isn't an object is refused")]
    public async Task BadSettings_AreRefused(string body)
    {
        var (id, _) = await Recording().ConfigureAwait(false);
        using var content = new StringContent(body, System.Text.Encoding.UTF8, "application/json");

        using var response = await Host.Client().PostAsync(new Uri($"/live/{id}/agenda", UriKind.Relative), content).ConfigureAwait(false);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
    }

    [Test]
    public async Task TheEventEndingSoon_IsTimeToWrapUp()
    {
        var (id, _) = await Recording().ConfigureAwait(false);
        var now = TimeProvider.System.GetUtcNow();

        var (_, later) = await Host.Set(id, new { endsAt = now.AddMinutes(30) }).ConfigureAwait(false);
        var (_, soon) = await Host.Set(id, new { endsAt = now.AddMinutes(4) }).ConfigureAwait(false);
        var (_, pressed) = await Host.Set(id, new { endsAt = (DateTimeOffset?)null, wrapUp = true }).ConfigureAwait(false);

        Assert.That(later.GetProperty("agenda").GetProperty("wrapUp").GetBoolean(), Is.False);
        Assert.That(soon.GetProperty("agenda").GetProperty("wrapUp").GetBoolean(), Is.True);
        Assert.That(pressed.GetProperty("agenda").GetProperty("wrapUp").GetBoolean(), Is.True);
    }

    private static JsonObject Yes(double p) => new() { ["type"] = "noul", ["noul"] = p };

    private static JsonObject Pick(string choice, double confidence = 0.9) => new() { ["type"] = "choice", ["choice"] = choice, ["confidence"] = confidence };

    /// <summary>Nothing found: every yes/no at 0.1, every choice its "nothing happened" option.</summary>
    private static JsonObject No(string key) =>
        key switch
        {
            "QuestionFate" => Pick("StillOpen"),
            "ItemStatus" => Pick("NotMentioned"),
            "ActionOwner" => Pick("Unclear"),
            _ => Yes(0.1),
        };
}
