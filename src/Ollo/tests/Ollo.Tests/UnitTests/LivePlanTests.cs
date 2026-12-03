using Ollo.Live.Agenda;

namespace Ollo.Tests.UnitTests;

/// <summary>What a live tick asks, in what order, within its budget.</summary>
[TestFixture]
public class LivePlanTests
{
    private static IReadOnlyList<string> Many(string prefix, int count) => Enumerable.Range(1, count).Select(i => string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{prefix}{i}")).ToList();

    [Test]
    public void WithTheAgendaOff_OnlyTagLiveIsAsked()
    {
        var plan = LivePlan.First(agenda: false, recall: true, Many("q", 3), Many("b", 3), Many("s", 3));

        Assert.That(plan.Select(a => a.Kind), Is.EqualTo(new[] { AskKind.Tag }));
    }

    [Test]
    public void AQuietTick_AsksEverything_InPriorityOrder()
    {
        var plan = LivePlan.First(agenda: true, recall: true, Many("q", 1), Many("b", 2), Many("s", 3));

        Assert.That(
            plan.Select(a => a.Kind),
            Is.EqualTo(new[] { AskKind.Tag, AskKind.Recall, AskKind.Question, AskKind.Brief, AskKind.Brief, AskKind.Section, AskKind.Section, AskKind.Section })
        );
        Assert.That(plan.Sum(a => a.Questions), Is.EqualTo(10));
    }

    [Test]
    public void ABusyTick_IsCappedPerKind_AndOverall_TheSectionsKeepTheirReserve()
    {
        var plan = LivePlan.First(agenda: true, recall: true, Many("q", 10), Many("b", 10), Many("s", 5));

        Assert.That(plan.Sum(a => a.Questions), Is.EqualTo(LivePlan.FirstRound));
        Assert.That(plan.Count(a => a.Kind == AskKind.Question), Is.EqualTo(LivePlan.MostQuestions));
        Assert.That(plan.Where(a => a.Kind == AskKind.Question).Select(a => a.Target), Is.EqualTo(Many("q", LivePlan.MostQuestions)), "the order given: newest first");
        Assert.That(plan.Count(a => a.Kind == AskKind.Brief), Is.EqualTo(LivePlan.FirstRound - LivePlan.SectionReserve - 3 - 1 - LivePlan.MostQuestions), "the Brief gives way to the reserve");
        Assert.That(plan.Where(a => a.Kind == AskKind.Section).Select(a => a.Target), Is.EqualTo(Many("s", LivePlan.SectionReserve)), "the type's first sections, in order");
        Assert.That(plan[^1].Kind, Is.EqualTo(AskKind.Section), "sections still come last");
    }

    [Test]
    public void WithoutSections_NothingIsReserved()
    {
        var plan = LivePlan.First(agenda: true, recall: true, Many("q", 10), Many("b", 10), []);

        Assert.That(plan.Sum(a => a.Questions), Is.EqualTo(LivePlan.FirstRound));
        Assert.That(plan.Count(a => a.Kind == AskKind.Brief), Is.EqualTo(LivePlan.FirstRound - 3 - 1 - LivePlan.MostQuestions));
    }

    [Test]
    public void AReserveTheSectionsDontUse_GoesBack()
    {
        var plan = LivePlan.First(agenda: true, recall: true, Many("q", 10), Many("b", 10), Many("s", 1));

        Assert.That(plan.Sum(a => a.Questions), Is.EqualTo(LivePlan.FirstRound));
        Assert.That(plan.Count(a => a.Kind == AskKind.Section), Is.EqualTo(1));
        Assert.That(plan.Count(a => a.Kind == AskKind.Brief), Is.EqualTo(LivePlan.FirstRound - 1 - 3 - 1 - LivePlan.MostQuestions), "one place kept, not two");
    }

    [Test]
    public void OnAQuietTick_TheSectionsTakeMoreThanTheirReserve()
    {
        var plan = LivePlan.First(agenda: true, recall: true, Many("q", 2), Many("b", 1), Many("s", 6));

        Assert.That(plan.Count(a => a.Kind == AskKind.Section), Is.EqualTo(LivePlan.MostSections));
    }

    [Test]
    public void WithoutAProject_RecallIsNotAsked()
    {
        var plan = LivePlan.First(agenda: true, recall: false, [], [], []);

        Assert.That(plan.Select(a => a.Kind), Is.EqualTo(new[] { AskKind.Tag }));
    }

    [Test]
    public void TheSecondRound_AsksOwnersFirst_WithinItsCaps()
    {
        var plan = LivePlan.Second(Many("a", 6), Many("p", 6));

        Assert.That(plan.Count(a => a.Kind == AskKind.Owner), Is.EqualTo(LivePlan.MostOwners));
        Assert.That(plan.Count(a => a.Kind == AskKind.Reversal), Is.EqualTo(LivePlan.MostPairs));
        Assert.That(plan.Sum(a => a.Questions), Is.LessThanOrEqualTo(LivePlan.SecondRound));
        Assert.That(plan[0].Kind, Is.EqualTo(AskKind.Owner));
    }

    [Test]
    public void Fit_StopsAtTheFirstAskThatDoesntFit()
    {
        var asks = new[] { new PlannedAsk(AskKind.Tag, Target: null, Questions: 3), new PlannedAsk(AskKind.Recall, Target: null, Questions: 1), new PlannedAsk(AskKind.Brief, "b", 1) };

        Assert.That(LivePlan.Fit(asks, budget: 3).Select(a => a.Kind), Is.EqualTo(new[] { AskKind.Tag }));
        Assert.That(LivePlan.Fit(asks, budget: 2), Is.Empty);
    }

    [Test]
    public void TheQuestionsSourcesWaitOn_ComeAfterTheMeetingsOwn_AtMostTwo()
    {
        var plan = LivePlan.First(agenda: true, recall: false, Many("q", 1), Many("b", 1), [], settle: Many("c", 3));

        Assert.That(plan.Select(a => a.Kind), Is.EqualTo(new[] { AskKind.Tag, AskKind.Question, AskKind.Settle, AskKind.Settle, AskKind.Brief }));
        Assert.That(plan.Where(a => a.Kind == AskKind.Settle).Select(a => a.Target), Is.EqualTo(Many("c", LivePlan.MostSettle)));
    }
}
