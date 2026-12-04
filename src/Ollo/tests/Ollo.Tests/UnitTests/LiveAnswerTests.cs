using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Ollo.Audio;
using Ollo.Context;
using Ollo.Live.Agenda;
using Ollo.Trains.Live.Tag;
using Trax.Core.Decisions;

namespace Ollo.Tests.UnitTests;

/// <summary>A question asked in the meeting about a card ("did that fix pass CI?"), answered from its sources: read-only, only the reference goes out.</summary>
[TestFixture]
public class LiveAnswerTests
{
    private static readonly LiveWindow Lines = new() { Before = "", LastLines = "[2:00] Call: Did the zip code fix pass CI yet?" };

    [Test]
    public async Task AQuestionAboutACard_IsAnswered_FromItsSourcesReadAgain()
    {
        var source = new Source();
        var (agenda, question, cards) = Agenda();

        await Checks(new Decider("Card1", "Checks", 0.9)).Answer(agenda, Lines, 120, question, cards, Sources(source), _ => Task.FromResult(false), CancellationToken.None);

        var card = agenda.View(t => t, DateTimeOffset.UnixEpoch, []).Context.Single();
        Assert.That(source.Looked, Is.EqualTo(new[] { "acme/WidgetShop#230" }), "only the reference goes out");
        Assert.That(card.Reply?.Text, Is.EqualTo("Tracker: Checks: 2 failing"));
        Assert.That((card.Reply?.Aspect, card.Reply?.Asked, card.Reply?.At), Is.EqualTo(("Checks", "Did the zip code fix pass CI yet?", 115.0)));
    }

    [TestCase("NotYet", "Checks", 0.9, TestName = "A question about none of the cards reads nothing")]
    [TestCase("Card1", "NotYet", 0.9, TestName = "A question a tracker couldn't answer reads nothing")]
    [TestCase("Card1", "Checks", 0.5, TestName = "A guess reads nothing")]
    public async Task NothingIsRead_Unless(string card, string aspect, double confidence)
    {
        var source = new Source();
        var (agenda, question, cards) = Agenda();

        await Checks(new Decider(card, aspect, confidence)).Answer(agenda, Lines, 120, question, cards, Sources(source), _ => Task.FromResult(false), CancellationToken.None);

        Assert.That(source.Looked, Is.Empty);
        Assert.That(agenda.View(t => t, DateTimeOffset.UnixEpoch, []).Context.Single().Reply, Is.Null);
    }

    [Test]
    public async Task AKeepLocalRecording_IsNeverReadAgain()
    {
        var source = new Source();
        var (agenda, question, cards) = Agenda();

        await Checks(new Decider("Card1", "Checks", 0.9)).Answer(agenda, Lines, 120, question, cards, Sources(source), _ => Task.FromResult(true), CancellationToken.None);

        Assert.That(source.Looked, Is.Empty);
    }

    [Test]
    public void TheSecondRound_AsksAboutOneNewQuestion_AfterTheOwnersAndPairs()
    {
        var plan = LivePlan.Second(["a1"], ["0"], ["q1", "q2"]);

        Assert.That(plan.Select(p => (p.Kind, p.Target)), Is.EqualTo(new[] { (AskKind.Owner, (string?)"a1"), (AskKind.Reversal, "0"), (AskKind.Answer, "q1") }));
    }

    private static (LiveAgenda Agenda, string Question, IReadOnlyList<AgendaEntry> Cards) Agenda()
    {
        var agenda = new LiveAgenda();
        var card = agenda.Add(new AgendaEntry { Id = "", Kind = AgendaKinds.Context, Text = "acme/WidgetShop#230", Status = AgendaKinds.Found, Probability = 1, Ref = "acme/widgetshop#230", At = 60 });
        agenda.Change(card, e => e.Card = ContextCard.Of(new ContextRef("acme", "WidgetShop", 230), [Facet("1 pending")]));
        var question = agenda.Add(new AgendaEntry { Id = "", Kind = AgendaKinds.Question, Text = "Did the zip code fix pass CI yet?", Lines = Lines.LastLines, At = 115, Status = AgendaKinds.Open, Probability = 0.9 });
        return (agenda, question, agenda.Following(AgendaKinds.Context, _ => true));
    }

    private static ContextFacet Facet(string checks) =>
        new() { Source = "server:tracker.example.org", SourceName = "Tracker", Kind = "pullRequest", Title = "Fix the zip code", State = "Review", Notes = [new ContextNote("Checks", checks), new ContextNote("Decided", "session")] };

    private static ContextSources Sources(IContextSource source) => new([source], Options.Create(new OlloOptions()), TimeProvider.System, NullLogger<ContextSources>.Instance);

    private static LiveChecks Checks(IDecider decider) =>
        new(new ServiceCollection().AddSingleton(decider).BuildServiceProvider().GetRequiredService<IServiceScopeFactory>(), TimeProvider.System, NullLogger<LiveChecks>.Instance);

    private sealed class Decider(string card, string aspect, double confidence) : IDecider
    {
        public Task<DecisionResult> Decide(DecisionRequest request, CancellationToken cancellationToken) =>
            Task.FromResult(new DecisionResult(new Dictionary<string, Answer>(StringComparer.Ordinal)
            {
                ["card"] = new ChoiceAnswer(card, confidence, new Dictionary<string, double>(StringComparer.Ordinal)),
                ["aspect"] = new ChoiceAnswer(aspect, confidence, new Dictionary<string, double>(StringComparer.Ordinal)),
            }));
    }

    private sealed class Source : IContextSource
    {
        public List<string> Looked { get; } = [];

        public string Key => "server:tracker.example.org";

        public string Name => "Tracker";

        public bool Configured => true;

        public Task<ContextSourceState> State(CancellationToken ct) => Task.FromResult(new ContextSourceState { Key = Key, Name = Name, Configured = true });

        public Task<IReadOnlyList<KnownRepository>> Repositories(CancellationToken ct) => Task.FromResult<IReadOnlyList<KnownRepository>>([]);

        public Task<ContextFacet> Look(ContextRef target, CancellationToken ct)
        {
            Looked.Add(target.ToString());
            return Task.FromResult(Facet("2 failing"));
        }
    }
}
