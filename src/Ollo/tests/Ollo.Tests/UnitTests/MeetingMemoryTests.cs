using System.Globalization;
using Ollo.Context;
using Ollo.Live.Agenda;
using Ollo.Machines;

namespace Ollo.Tests.UnitTests;

/// <summary>The meeting so far, as the live checks read it: written from the agenda, newest first, bounded.</summary>
[TestFixture]
public class MeetingMemoryTests
{
    [Test]
    public void AnEmptyAgenda_HasNoMemory()
    {
        Assert.That(new LiveAgenda().SoFar(gist: null), Is.Null);
    }

    [Test]
    public void TheMemory_IsOnlyForTheProjectTheModelWasChosenFor()
    {
        var agenda = new LiveAgenda();
        agenda.Apply(new AgendaSettings { SetsProject = true, ProjectKey = "p1" });
        agenda.Add(Entry(AgendaKinds.Decision, "We ship on Friday.", 60));

        Assert.That(agenda.SoFar("gist", routedFor: "p1"), Does.Contain("We ship on Friday."));
        Assert.That(agenda.SoFar("gist", routedFor: "p2"), Is.Null, "filed under p1 after the tick was routed for p2");
        Assert.That(agenda.SoFar("gist", routedFor: null), Is.Null);
    }

    [Test]
    public void TheMemory_HoldsTheGist_TheReferences_DecisionsActionsAndQuestions_NewestFirst()
    {
        var agenda = new LiveAgenda();
        agenda.SetSections("Standup", [new TypeSection { Name = "Blockers", Instruction = "What is stuck." }, new TypeSection { Name = "Updates", Instruction = "What moved." }]);
        agenda.Add(Entry(AgendaKinds.Decision, "We ship on Friday.", 60));
        agenda.Add(Entry(AgendaKinds.Decision, "Sessions, not tokens.", 130));
        var action = agenda.Add(Entry(AgendaKinds.Action, "I'll write the zip code test.", 200));
        agenda.Change(action, e => e.Status = "You");
        agenda.Add(Entry(AgendaKinds.Question, "Who reviews it?", 250));
        var answered = agenda.Add(Entry(AgendaKinds.Question, "Is staging up?", 90));
        agenda.Change(answered, e => e.Status = AgendaKinds.Answered);
        agenda.Add(Entry(AgendaKinds.Section, "The deploy is stuck on review.", 30));
        var context = agenda.Add(new AgendaEntry
        {
            Id = "", Kind = AgendaKinds.Context, Text = "acme/Widgets#238", At = 120, Status = AgendaKinds.Found, Probability = 1, Ref = "acme/widgets#238",
        });
        agenda.Change(context, e => e.Card = Card());

        var memory = agenda.SoFar("Kim and Sam went over the zip code bug.") ?? "";

        Assert.That(memory, Does.StartWith(MeetingMemory.Heading));
        Assert.That(memory, Does.Contain("So far: Kim and Sam went over the zip code bug."));
        Assert.That(memory, Does.Contain("- acme/Widgets#238 (pull request, OPEN): Fix the zip code lookup. Tracker: Checks: 2 failing; waits on: Sessions or tokens?"));
        Assert.That(memory.IndexOf("Sessions, not tokens.", StringComparison.Ordinal), Is.LessThan(memory.IndexOf("We ship on Friday.", StringComparison.Ordinal)), "newest first");
        Assert.That(memory, Does.Contain("- [3:20] I'll write the zip code test. (taken on by You)"));
        Assert.That(memory, Does.Contain("Open questions:\n- [4:10] Who reviews it?"));
        Assert.That(memory, Does.Contain("- [1:30] Is staging up? (answered)"));
        Assert.That(memory, Does.EndWith("Sections spoken to: Blockers"));
    }

    [Test]
    public void DismissedItems_AreLeftOut()
    {
        var agenda = new LiveAgenda();
        agenda.Add(Entry(AgendaKinds.Decision, "We keep this.", 10));
        var wrong = agenda.Add(Entry(AgendaKinds.Decision, "Not a decision at all.", 20));
        agenda.Judge(wrong, keep: false);

        var memory = agenda.SoFar(gist: null);

        Assert.That(memory, Does.Contain("We keep this."));
        Assert.That(memory, Does.Not.Contain("Not a decision at all."));
    }

    [Test]
    public void ALongMeeting_KeepsTheNewestItems_WithinTheBound()
    {
        var agenda = new LiveAgenda();
        for (var i = 0; i < 40; i++)
        {
            agenda.Add(Entry(AgendaKinds.Decision, string.Create(CultureInfo.InvariantCulture, $"Decision {i}: ") + new string('d', 150), i * 10));
            agenda.Add(Entry(AgendaKinds.Action, string.Create(CultureInfo.InvariantCulture, $"Action {i}: ") + new string('a', 150), i * 10 + 5));
            agenda.Add(Entry(AgendaKinds.Question, string.Create(CultureInfo.InvariantCulture, $"Question {i}: ") + new string('q', 150), i * 10 + 7));
        }

        var memory = agenda.SoFar(new string('g', 2000)) ?? "";

        Assert.That(memory.Length, Is.LessThanOrEqualTo(MeetingMemory.Most));
        Assert.That(memory, Does.Contain("Decision 39:"));
        Assert.That(memory, Does.Not.Contain("Decision 0:"));
    }

    [Test]
    public void ALongItem_IsCut()
    {
        var agenda = new LiveAgenda();
        agenda.Add(Entry(AgendaKinds.Decision, new string('x', 500), 10));

        var line = (agenda.SoFar(gist: null) ?? "").Split('\n').Single(l => l.StartsWith("- ", StringComparison.Ordinal));

        Assert.That(line, Does.EndWith("…"));
        Assert.That(line.Length, Is.LessThan(MeetingMemory.MostItem + 20));
    }

    [Test]
    public void ACardsPast_ComesWithIt_AndGoesWhenTheRecordingIsFiledElsewhere()
    {
        var agenda = new LiveAgenda();
        agenda.Apply(new AgendaSettings { SetsProject = true, ProjectKey = "p1" });
        var before = agenda.Add(Context("acme/Widgets#238"));
        Assert.That(agenda.PastToRead(), Is.EqualTo((true, "p1")));

        agenda.SetPast("p1", Past(("acme/widgets#238", "p1"), ("acme/widgets#9", "p2")));
        var after = agenda.Add(Context("acme/Widgets#9"));

        Assert.That(agenda.PastToRead().Due, Is.False);
        Assert.That(Card(agenda, before).Past.Select(p => p.From.Title), Is.EqualTo(new[] { "Planning" }), "a card up before the past was read gets it too");
        Assert.That(Card(agenda, after).Past, Has.Count.EqualTo(1));

        agenda.Apply(new AgendaSettings { SetsProject = true, ProjectKey = "p2" });
        Assert.That(Card(agenda, before).Past, Is.Empty);
        Assert.That(agenda.PastToRead(), Is.EqualTo((true, "p2")));
        agenda.SetPast("p1", Past(("acme/widgets#238", "p1")));
        Assert.That(Card(agenda, before).Past, Is.Empty, "read for the project it was filed under before: ignored");
    }

    [Test]
    public void OnlyTheRecordingsOwnProjectsPast_GoesToTheModel()
    {
        var agenda = new LiveAgenda();
        agenda.Apply(new AgendaSettings { SetsProject = true, ProjectKey = "p1" });
        agenda.Add(Context("acme/Widgets#238"));
        agenda.Add(Context("acme/Widgets#9"));
        agenda.SetPast("p1", Past(("acme/widgets#238", "p1"), ("acme/widgets#9", "p2")));

        var memory = agenda.SoFar(gist: null) ?? "";

        Assert.That(memory, Does.Contain("acme/Widgets#238 (not looked up). Last discussed 2026-11-26: decided Sessions, not tokens; Sam took the test (done)"));
        Assert.That(memory, Does.Contain("- acme/Widgets#9 (not looked up)\n"));
    }

    [Test]
    public void TheEventsSettings_AreRead_NamesOnly_WithinBounds()
    {
        var read = AgendaSettings.Read(new System.Text.Json.Nodes.JsonObject
        {
            ["event"] = new System.Text.Json.Nodes.JsonObject { ["title"] = " Widgets weekly ", ["attendees"] = new System.Text.Json.Nodes.JsonArray("Kim", " ", "Sam") },
        });
        var cleared = AgendaSettings.Read(new System.Text.Json.Nodes.JsonObject { ["event"] = null });
        var tooMany = AgendaSettings.Read(new System.Text.Json.Nodes.JsonObject
        {
            ["event"] = new System.Text.Json.Nodes.JsonObject { ["title"] = "x", ["attendees"] = new System.Text.Json.Nodes.JsonArray([.. Enumerable.Range(0, MeetingEvent.MostAttendees + 1).Select(_ => (System.Text.Json.Nodes.JsonNode?)"n")]) },
        });

        Assert.That(read?.Event?.Title, Is.EqualTo("Widgets weekly"));
        Assert.That(read?.Event?.Attendees, Is.EqualTo(new[] { "Kim", "Sam" }));
        Assert.That((cleared?.SetsEvent, cleared?.Event), Is.EqualTo((true, (MeetingEvent?)null)));
        Assert.That(tooMany, Is.Null);
    }

    [Test]
    public void TheProjectsOpenItems_AreInTheMemory_UntilDone()
    {
        var agenda = new LiveAgenda();
        agenda.Apply(new AgendaSettings { SetsProject = true, ProjectKey = "p1" });
        agenda.SetMemory(new ProjectMemory("p1", new Ollo.Trains.Brief.BriefView
        {
            OpenItems = [new Ollo.Trains.Brief.BriefItem { Sha256 = "s", Title = "Kickoff", Date = new DateTimeOffset(2026, 11, 26, 9, 0, 0, TimeSpan.Zero), Owner = "Sam", Text = "Send the notes" }],
            Decisions = [],
        }, [], []));

        Assert.That(agenda.SoFar(gist: null), Does.Contain("Open action items from earlier meetings:\n- Sam: Send the notes (from Kickoff, 2026-11-26)"));
        agenda.Change(agenda.Following(AgendaKinds.Brief, _ => true)[0].Id, e => e.Status = AgendaKinds.Done);
        Assert.That(agenda.SoFar(gist: null), Is.Null);
    }

    private static AgendaEntry Context(string reference) =>
        new() { Id = "", Kind = AgendaKinds.Context, Text = reference, Status = AgendaKinds.Local, Probability = 1, Ref = reference.ToLowerInvariant() };

    private static AgendaItem Card(LiveAgenda agenda, string id) =>
        agenda.View(t => t, DateTimeOffset.UnixEpoch, []).Context.Single(c => string.Equals(c.Id, id, StringComparison.Ordinal));

    private static Dictionary<string, IReadOnlyList<PastMeeting>> Past(params (string Key, string Project)[] meetings) =>
        meetings.ToDictionary(
            m => m.Key,
            m => (IReadOnlyList<PastMeeting>)[
                new PastMeeting
                {
                    From = new EarlierMeetingRef("abc", "Planning", new DateTimeOffset(2026, 11, 26, 9, 0, 0, TimeSpan.Zero)), ProjectKey = m.Project,
                    Decisions = ["Sessions, not tokens"], Actions = [new PastAction("Sam", "the test", Done: true)],
                },
            ],
            StringComparer.Ordinal);

    private static AgendaEntry Entry(string kind, string text, double at) =>
        new()
        {
            Id = "", Kind = kind, Text = text, At = at, Probability = 0.9, Section = kind is AgendaKinds.Section ? "Blockers" : null,
            Status = kind switch { AgendaKinds.Question => AgendaKinds.Open, AgendaKinds.Action => AgendaKinds.Pending, _ => AgendaKinds.Found },
        };

    private static ContextCard Card() =>
        ContextCard.Of(
            new ContextRef("acme", "Widgets", 238),
            [
                new ContextFacet
                {
                    Source = "server:tracker.example.org", SourceName = "Tracker", Kind = "pullRequest", Title = "Fix the zip code lookup", State = "OPEN",
                    Notes = [new ContextNote("Checks", "2 failing")],
                    Question = new ContextQuestion { Id = "q1", Text = "Sessions or tokens?", Options = [] },
                },
            ]);
}
