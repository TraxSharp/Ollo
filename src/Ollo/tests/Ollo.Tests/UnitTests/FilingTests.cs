using Ollo.Context;
using Ollo.Live.Agenda;

namespace Ollo.Tests.UnitTests;

/// <summary>
/// What a meeting's filed work says wherever it goes (the item, who took it on, the meeting, the lines quoted, never
/// more), where it may go, and that the live agenda files an item to a source once.
/// </summary>
[TestFixture]
public class FilingTests
{
    private static readonly DateTimeOffset Day = new(2026, 12, 3, 15, 0, 0, TimeSpan.Zero);

    private static WorkToFile Work(string kind = WorkKinds.Action, params string[] evidence) =>
        new() { Kind = kind, Text = "Send the\n notes", Owner = kind is WorkKinds.Action ? "Dana" : null, Evidence = evidence, Meeting = "Weekly sync", Date = Day };

    [Test]
    public void AnAction_SaysWhatWhoAndWhichMeeting_AndQuotesTheLines()
    {
        var body = FilingText.Body(Work(WorkKinds.Action, "Dana: I'll send the notes\ntonight.", "You: Thanks."));

        Assert.That(body, Is.EqualTo(
            "Action item: Send the notes\nOwner: Dana\n\nFrom the meeting “Weekly sync” on 2026-12-03, recorded with Ollo.\n\nWhat was said:\n\n> Dana: I'll send the notes tonight.\n> You: Thanks."));
    }

    [Test]
    public void ADecision_IsDecided_AndItsTitleSaysSo()
    {
        Assert.That(FilingText.Body(Work(WorkKinds.Decision)), Is.EqualTo("Decided: Send the notes\n\nFrom the meeting “Weekly sync” on 2026-12-03, recorded with Ollo."));
        Assert.That(FilingText.Title(WorkKinds.Decision, "Ship it"), Is.EqualTo("Decided: Ship it"));
    }

    [Test]
    public void OnlyAFewLines_AreQuoted_EachCutShort()
    {
        var many = Enumerable.Range(1, 10).Select(i => new string('x', 900) + i.ToString(System.Globalization.CultureInfo.InvariantCulture)).ToArray();

        var quotes = FilingText.Quotes(many);

        Assert.That(quotes, Has.Count.EqualTo(FilingText.MostQuotes));
        Assert.That(quotes.All(q => q.Length == FilingText.MostQuote && q.EndsWith('…')), Is.True);
        Assert.That(FilingText.Title(WorkKinds.Action, new string('y', 300)), Has.Length.EqualTo(FilingText.MostTitle));
    }

    [Test]
    public void AnOptionThatTakesNoQuotes_SendsOnlyTheItem_WithinItsLength()
    {
        var work = Work(WorkKinds.Decision, "Kim: let's keep it in the session.");

        Assert.That(FilingText.Body(work, new FilingOption("d", "Decision", OnRef: true, Titled: false, Quotes: false, MaxLength: 400)), Is.EqualTo("Decided: Send the notes"));
        var long_ = work with { Text = new string('z', 600) };
        var cut = FilingText.Body(long_, new FilingOption("d", "Decision", OnRef: true, Titled: false, Quotes: false, MaxLength: 400));
        Assert.That((cut.Length, cut[..12], cut[^1]), Is.EqualTo((400, "Decided: zzz", '…')));
    }

    [Test]
    public void AnOptionThatTakesQuotes_LeavesTheLastOnesOut_BeforeItCuts()
    {
        var work = Work(WorkKinds.Action, "Dana: " + new string('a', 200), "You: " + new string('b', 200));
        var whole = FilingText.Body(work);

        Assert.That(FilingText.Body(work, new FilingOption("i", "Idea", OnRef: false, Titled: true)), Is.EqualTo(whole), "no limit: the whole text");
        var shorter = FilingText.Body(work, new FilingOption("i", "Idea", OnRef: false, Titled: true, Quotes: true, MaxLength: whole.Length - 10));
        Assert.That(shorter, Does.Contain("> Dana: aaa").And.Not.Contain("> You:"));
        Assert.That(FilingText.Body(work, new FilingOption("i", "Idea", OnRef: false, Titled: true, Quotes: true, MaxLength: 30)), Has.Length.EqualTo(30));
    }

    [TestCase("acme/web#12", "acme/web#12", null)]
    [TestCase("acme/web", null, "acme/web")]
    [TestCase("acme/web#0", null, null)]
    [TestCase("acme/web#x", null, null)]
    [TestCase("web#12", null, null)]
    [TestCase("acme/web 12", null, null)]
    [TestCase("a/b/c", null, null)]
    [TestCase("", null, null)]
    public void ATarget_IsAReferenceOrARepository(string text, string? reference, string? repository)
    {
        var target = FilingTarget.Parse(text);

        Assert.That(target?.Ref?.ToString(), Is.EqualTo(reference));
        Assert.That(target?.Repository?.Repository, Is.EqualTo(repository));
    }

    [Test]
    public void ALiveItem_IsFiledToEachSourceOnce()
    {
        var agenda = new LiveAgenda();
        var id = agenda.Add(new AgendaEntry { Id = "", Kind = AgendaKinds.Action, Text = "I'll send the notes", Status = "You", Probability = 1 });
        var filed = new FiledWork { Url = "https://github.com/acme/web/issues/3", Title = "Send the notes", Source = "github", SourceName = "GitHub", How = "issue", Target = "acme/web" };

        Assert.That(agenda.StartFiling(id, "github"), Is.True);
        Assert.That(agenda.StartFiling(id, "github"), Is.False, "a second click while the first is on its way");
        agenda.EndFiling(id, "github", filed: null);
        Assert.That(agenda.StartFiling(id, "github"), Is.True, "a failed one may be tried again");
        agenda.EndFiling(id, "github", filed);

        Assert.That(agenda.StartFiling(id, "github"), Is.False, "filed there already");
        Assert.That(agenda.StartFiling(id, "server:tracker.example.org"), Is.True, "another source may still take it");
        Assert.That(agenda.View(t => t, Day, []).Actions.Single().Filed.Single().Url, Is.EqualTo(filed.Url));
        Assert.That(agenda.WorkItem(id)?.Filed, Has.Count.EqualTo(1));
    }

    [Test]
    public void OnlyActionsAndDecisions_AreFiled()
    {
        var agenda = new LiveAgenda();
        var question = agenda.Add(new AgendaEntry { Id = "", Kind = AgendaKinds.Question, Text = "What's the budget?", Status = AgendaKinds.Open, Probability = 1 });

        Assert.That(agenda.WorkItem(question), Is.Null);
    }
}
