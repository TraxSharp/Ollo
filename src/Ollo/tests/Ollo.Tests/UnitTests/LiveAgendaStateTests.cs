using System.Text.Json.Nodes;
using Ollo.Live;
using Ollo.Live.Agenda;
using Ollo.Trains.Brief;

namespace Ollo.Tests.UnitTests;

/// <summary>The live agenda's own state: its settings, its lists' order, Wrap up, talk time and matching.</summary>
[TestFixture]
public class LiveAgendaStateTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 2, 10, 0, 0, TimeSpan.Zero);

    private static string Same(string text) => text;

    [Test]
    public void AnsweredQuestions_MoveDown_AndOnlyOpenOnesAreNotDiscussed()
    {
        var agenda = new LiveAgenda();
        var first = agenda.Add(Entry(AgendaKinds.Question, "What's the budget?", at: 10));
        agenda.Add(Entry(AgendaKinds.Question, "Who owns it?", at: 20));
        agenda.Change(first, e =>
        {
            e.Status = AgendaKinds.Answered;
            e.StatusAt = 30;
        });

        var view = agenda.View(Same, Now, []);

        Assert.That(view.Questions.Select(q => q.Text), Is.EqualTo(new[] { "Who owns it?", "What's the budget?" }));
        Assert.That(view.NotDiscussed.Select(q => q.Text), Is.EqualTo(new[] { "Who owns it?" }));
    }

    [Test]
    public void TheBrief_ComesFromTheProject_DoneItemsLast_AndUntouchedOnesNotDiscussed()
    {
        var agenda = new LiveAgenda();
        agenda.Apply(new AgendaSettings { SetsProject = true, ProjectKey = "p1" });
        Assert.That(agenda.MemoryToRead, Is.EqualTo("p1"));
        agenda.SetMemory(Memory("p1", "Send the notes", "Book the room"));
        var send = agenda.Following(AgendaKinds.Brief, _ => true).First(e => string.Equals(e.Text, "Send the notes", StringComparison.Ordinal)).Id;
        agenda.Change(send, e => e.Status = AgendaKinds.Done);

        var view = agenda.View(Same, Now, []);

        Assert.That(agenda.MemoryToRead, Is.Null);
        Assert.That(view.Brief.Select(b => (b.Text, b.Status)), Is.EqualTo(new[] { ("Book the room", "Open"), ("Send the notes", "Done") }));
        Assert.That(view.NotDiscussed.Select(b => b.Text), Is.EqualTo(new[] { "Book the room" }));
        Assert.That(view.Brief[0].From?.Title, Is.EqualTo("Kickoff"));
    }

    [Test]
    public void AnotherProject_ReplacesTheBrief()
    {
        var agenda = new LiveAgenda();
        agenda.Apply(new AgendaSettings { SetsProject = true, ProjectKey = "p1" });
        agenda.SetMemory(Memory("p1", "Send the notes"));
        agenda.Apply(new AgendaSettings { SetsProject = true, ProjectKey = "p2" });
        agenda.SetMemory(Memory("p1", "Late answer for p1"));
        agenda.SetMemory(Memory("p2", "Hire a designer"));

        Assert.That(agenda.View(Same, Now, []).Brief.Select(b => b.Text), Is.EqualTo(new[] { "Hire a designer" }));
    }

    [Test]
    public void FilingTheRecordingElsewhere_DropsTheLastProjectsBriefAndMemory_AtOnce()
    {
        var agenda = new LiveAgenda();
        agenda.Apply(new AgendaSettings { SetsProject = true, ProjectKey = "kept" });
        agenda.SetMemory(Memory("kept", "Wire the escrow"));
        Assert.That(agenda.Following(AgendaKinds.Brief, _ => true).Single().Project, Is.EqualTo("kept"));

        agenda.Apply(new AgendaSettings { SetsProject = true, ProjectKey = null });

        Assert.That(agenda.Following(AgendaKinds.Brief, _ => true), Is.Empty, "no project: nothing of the last one is left to ask about");
        Assert.That(agenda.Memory.Items, Is.Empty);
        Assert.That(agenda.View(Same, Now, []).Brief, Is.Empty);

        agenda.Apply(new AgendaSettings { SetsProject = true, ProjectKey = "kept" });
        Assert.That(agenda.MemoryToRead, Is.EqualTo("kept"), "back to it: its memory is read again");
    }

    [Test]
    public void ADismissedItem_IsNotShown_AndNamesTheRunThatMadeIt()
    {
        var agenda = new LiveAgenda();
        var id = agenda.Add(Entry(AgendaKinds.Decision, "Ship it", at: 5, run: 42));

        Assert.That(agenda.Judge(id, keep: false), Is.EqualTo(("decision", "Found", (long?)42)));
        Assert.That(agenda.View(Same, Now, []).Decisions, Is.Empty);
        Assert.That(agenda.Judge("nope", keep: true), Is.Null);
    }

    [Test]
    public void CorrectionsApply_WhenShown()
    {
        var agenda = new LiveAgenda();
        agenda.Add(Entry(AgendaKinds.Action, "Ask cube a nettie", at: 5));

        var view = agenda.View(t => t.Replace("cube a nettie", "Kubernetes", StringComparison.Ordinal), Now, []);

        Assert.That(view.Actions[0].Text, Is.EqualTo("Ask Kubernetes"));
    }

    [Test]
    public void WithTheAgendaOff_NothingIsShown()
    {
        var agenda = new LiveAgenda();
        agenda.Add(Entry(AgendaKinds.Question, "What's the budget?", at: 10));
        agenda.Apply(new AgendaSettings { On = false });

        var view = agenda.View(Same, Now, [new LiveLine(0, 0, 5, "You", "Hi")]);

        Assert.That(view.On, Is.False);
        Assert.That(view.Questions, Is.Empty);
        Assert.That(view.Talk, Is.Null);
    }

    [TestCase(30, false, false, TestName = "Half an hour before the end is not time to wrap up")]
    [TestCase(5, false, true, TestName = "Five minutes before the end is time to wrap up")]
    [TestCase(-10, false, true, TestName = "After the end is time to wrap up")]
    [TestCase(null, false, false, TestName = "Without an end it is not time to wrap up")]
    [TestCase(null, true, true, TestName = "Wrap up pressed is time to wrap up")]
    public void WrapUp(int? minutesLeft, bool pressed, bool expected)
    {
        var agenda = new LiveAgenda();
        agenda.Apply(new AgendaSettings { SetsEnd = true, EndsAt = minutesLeft is { } m ? Now.AddMinutes(m) : null, WrapUp = pressed });

        Assert.That(agenda.View(Same, Now, []).WrapUp, Is.EqualTo(expected));
    }

    [Test]
    public void TalkTime_IsSharesOfSpeech_AndNotesALongMonologue()
    {
        var lines = new List<LiveLine> { new(0, 0, 60, "Call", "…") };
        for (var i = 0; i < 4; i++)
            lines.Add(new LiveLine(i + 1, 60 + (i * 50), 105 + (i * 50), "You", "…"));

        var talk = TalkTime.Of(lines, notes: true);

        Assert.That((talk.You, talk.Call), Is.EqualTo((180.0, 60.0)));
        Assert.That(talk.YouShare, Is.EqualTo(0.75));
        Assert.That(talk.Note, Is.EqualTo("You've talked for 3 minutes without the call side speaking."));
        Assert.That(TalkTime.Of(lines, notes: false).Note, Is.Null);
        Assert.That(TalkTime.Of([.. lines, new LiveLine(9, 300, 302, "Call", "Yes.")], notes: true).Note, Is.Null, "the call spoke since");
        Assert.That(TalkTime.Of([], notes: true), Is.EqualTo(new LiveTalk(0, 0, 0, 0)));
    }

    [Test]
    public void Settings_TakeOnlyWhatIsSent()
    {
        var settings = AgendaSettings.Read(JsonNode.Parse("""{ "on": false, "projectKey": null, "endsAt": "2026-12-02T10:30:00Z" }""")?.AsObject() ?? throw new AssertionException("not an object"));

        Assert.That(settings, Is.Not.Null);
        Assert.That((settings?.On, settings?.TalkNotes, settings?.SetsProject, settings?.ProjectKey, settings?.SetsType), Is.EqualTo(((bool?)false, (bool?)null, true, (string?)null, false)));
        Assert.That(settings?.EndsAt, Is.EqualTo(new DateTimeOffset(2026, 12, 2, 10, 30, 0, TimeSpan.Zero)));
    }

    [Test]
    public void Likeness_ByWords_IsTheShareOfTheItemsWordsSaid()
    {
        var from = new EarlierMeetingRef("s", "Kickoff", Now);
        var items = new[] { new RememberedItem("action", "You: Send the notes", from, Vector: null), new RememberedItem("decision", "Hire a designer", from, Vector: null) };

        var best = Likeness.Best(items, "I sent the notes yesterday", vector: null, Likeness.RecallByMeaning, Likeness.RecallByWords).ToList();

        Assert.That(best.Select(i => i.Text), Is.EqualTo(new[] { "You: Send the notes" }));
    }

    private static AgendaEntry Entry(string kind, string text, double at, long? run = null) =>
        new() { Id = "", Kind = kind, Text = text, At = at, Run = run, Probability = 0.9, Status = string.Equals(kind, AgendaKinds.Question, StringComparison.Ordinal) ? AgendaKinds.Open : AgendaKinds.Found };

    private static ProjectMemory Memory(string project, params string[] items) =>
        new(
            project,
            new BriefView { OpenItems = [.. items.Select(i => new BriefItem { Sha256 = "s", Title = "Kickoff", Date = Now.AddDays(-7), Owner = "You", Text = i })], Decisions = [] },
            [],
            []
        );
}
