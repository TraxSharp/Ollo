using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Ollo.Context;
using Ollo.Live.Agenda;
using Ollo.Trains.Live.Tag;
using Trax.Core.Decisions;

namespace Ollo.Tests.UnitTests;

/// <summary>
/// A design review's question on a context card, settled by the meeting: the model is asked which of the question's
/// own options the room agreed on, and a sure answer shows as a suggestion; nothing is sent.
/// </summary>
[TestFixture]
public class LiveSettleTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 3, 10, 0, 0, TimeSpan.Zero);

    private static readonly LiveWindow Lines = new()
    {
        Before = "[1:00] Call: So where does the zip code go?",
        LastLines = "[1:10] You: Let's keep it in the session.\n[1:14] Call: Agreed, session it is.",
    };

    [Test]
    public async Task TheOptionTheRoomAgreedOn_IsSuggested_WithTheQuestionsOwnOptions()
    {
        var decider = new FakeDecider("Option1", 0.9);
        var (agenda, id) = Card(Picker());

        await Checks(decider).Settle(agenda, Lines, at: 70, id, CancellationToken.None);

        var item = agenda.View(t => t, Now, []).Context.Single();
        Assert.That((item.Suggestion?.Option, item.Suggestion?.Source, item.Suggestion?.At), Is.EqualTo(("Session", "server:tracker.example.org", 70.0)));
        var asked = decider.Asked.Single().Questions.Single() as ChoiceQuestion;
        Assert.That(asked?.Options.Select(o => o.Description), Is.EqualTo(new[] { "Session: Lost when the tab closes", "Cookie", "The lines don't settle on any of these options (yet)." }));
        Assert.That(decider.Asked.Single().State, Is.EqualTo(new SettleWindow { Question = "Where should the zip code live?", Before = Lines.Before, LastLines = Lines.LastLines }));
    }

    [TestCase("NotYet", 0.95, TestName = "Not settled yet")]
    [TestCase("Option2", 0.5, TestName = "Not sure enough")]
    public async Task NothingIsSuggested(string choice, double confidence)
    {
        var (agenda, id) = Card(Picker());

        await Checks(new FakeDecider(choice, confidence)).Settle(agenda, Lines, at: 70, id, CancellationToken.None);

        Assert.That(agenda.View(t => t, Now, []).Context.Single().Suggestion, Is.Null);
    }

    [Test]
    public async Task AQuestionThatTakesWords_IsSuggestedTheWordsSaid()
    {
        var (agenda, id) = Card(new ContextQuestion { Id = "q2", Text = "Should returning visitors keep it?", Options = [] });

        await Checks(new FakeDecider("Answered", 0.8)).Settle(agenda, Lines, at: 70, id, CancellationToken.None);

        var suggestion = agenda.View(t => t, Now, []).Context.Single().Suggestion;
        Assert.That(suggestion?.Option, Is.Null);
        Assert.That(suggestion?.Words, Is.EqualTo("Let's keep it in the session. Agreed, session it is."));
    }

    [Test]
    public async Task ASuggestion_GoesAway_WhenTheQuestionChanges()
    {
        var (agenda, id) = Card(Picker());
        await Checks(new FakeDecider("Option1", 0.9)).Settle(agenda, Lines, at: 70, id, CancellationToken.None);

        agenda.Change(id, e => e.Card = Of(Picker() with { Id = "next" }));

        Assert.That(agenda.View(t => t, Now, []).Context.Single().Suggestion, Is.Null);
    }

    [Test]
    public void SeveralQuestionsAtOnce_AreAnsweredByHand_NotSettled()
    {
        var (agenda, id) = Card(Picker() with { Options = [], Parts = [new ContextQuestionPart("A?", Header: null, MultiSelect: false, []), new ContextQuestionPart("B?", Header: null, MultiSelect: false, [])] });

        Assert.That(LiveChecks.Waiting(agenda.Following(AgendaKinds.Context, e => string.Equals(e.Id, id, StringComparison.Ordinal)).Single()), Is.Null);
    }

    private static ContextQuestion Picker() =>
        new()
        {
            Id = "q1", Asker = "design review", Text = "Where should the zip code live?",
            Options = [new ContextOption("Session", "Lost when the tab closes", Recommended: true), new ContextOption("Cookie", Description: null, Recommended: false)],
        };

    private static ContextCard Of(ContextQuestion question) =>
        ContextCard.Of(new ContextRef("acme", "WidgetShop", 230), [new ContextFacet { Source = "server:tracker.example.org", SourceName = "Tracker", Kind = "issue", Question = question }]);

    private static (LiveAgenda Agenda, string Id) Card(ContextQuestion question)
    {
        var agenda = new LiveAgenda();
        var id = agenda.Add(new AgendaEntry { Id = "", Kind = AgendaKinds.Context, Text = "acme/WidgetShop#230", Status = AgendaKinds.Found, Probability = 1, Ref = "x" });
        agenda.Change(id, e => e.Card = Of(question));
        return (agenda, id);
    }

    private static LiveChecks Checks(IDecider decider)
    {
        var services = new ServiceCollection().AddSingleton(decider).BuildServiceProvider();
        return new LiveChecks(services.GetRequiredService<IServiceScopeFactory>(), TimeProvider.System, NullLogger<LiveChecks>.Instance);
    }

    private sealed class FakeDecider(string choice, double confidence) : IDecider
    {
        public List<DecisionRequest> Asked { get; } = [];

        public Task<DecisionResult> Decide(DecisionRequest request, CancellationToken cancellationToken)
        {
            Asked.Add(request);
            return Task.FromResult(new DecisionResult(new Dictionary<string, Answer>(StringComparer.Ordinal)
            {
                ["settled"] = new ChoiceAnswer(choice, confidence, new Dictionary<string, double>(StringComparer.Ordinal)),
            }));
        }
    }
}
