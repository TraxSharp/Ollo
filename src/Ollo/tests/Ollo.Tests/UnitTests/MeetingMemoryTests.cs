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
