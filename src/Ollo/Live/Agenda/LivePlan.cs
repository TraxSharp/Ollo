namespace Ollo.Live.Agenda;

/// <summary>
/// What a live tick asks, within its budget. The model server has one card, so every tick's questions are capped and go
/// out together (<see cref="Decisions.DecisionBatch"/>): at most <see cref="FirstRound"/> questions about the newest
/// lines, then at most <see cref="SecondRound"/> about what they found. Over the cap, the first kinds win, in this order:
/// <list type="number">
/// <item>TagLive (3 questions), always: it finds what the rest follow up;</item>
/// <item>recall (1), with a project: it shares TagLive's window, so it rides in the same request;</item>
/// <item>open questions, the newest first, at most <see cref="MostQuestions"/>;</item>
/// <item>the questions sources wait on (a design review's, on a context card), the newest first, at most <see cref="MostSettle"/>;</item>
/// <item>the Brief's open items, the likeliest first (their words said now), then the least asked, at most <see cref="MostBrief"/>;</item>
/// <item>the meeting type's sections, in order, at most <see cref="MostSections"/>.</item>
/// </list>
/// Except that <see cref="SectionReserve"/> of the places are kept for the sections when the type has any, so a busy
/// tick of questions and Brief items doesn't leave the sections out every time; a reserve the sections don't use (a
/// type with one section) goes back to the others.
/// The second round asks who took on each task just found (at most <see cref="MostOwners"/>), and whether each decision
/// just found reverses one of the project's recent decisions (its likeliest pairs, at most <see cref="MostPairs"/>), and
/// which card a question just found is about, to answer it from the card's sources (at most <see cref="MostAnswers"/>).
/// </summary>
public static class LivePlan
{
    public const int FirstRound = 16;
    public const int SecondRound = 8;
    public const int MostQuestions = 6;
    public const int MostSettle = 2;
    public const int MostBrief = 6;
    public const int MostSections = 6;
    public const int SectionReserve = 2;
    public const int MostOwners = 4;
    public const int MostPairs = 4;

    /// <summary>Questions just found that may be answered from a card's sources, a tick.</summary>
    public const int MostAnswers = 1;

    /// <summary>The first round: <paramref name="agenda"/> false (the agenda is off) asks TagLive only.</summary>
    public static IReadOnlyList<PlannedAsk> First(
        bool agenda,
        bool recall,
        IReadOnlyList<string> openQuestions,
        IReadOnlyList<string> briefItems,
        IReadOnlyList<string> sections,
        IReadOnlyList<string>? settle = null
    )
    {
        var asks = new List<PlannedAsk> { new(AskKind.Tag, Target: null, Questions: 3) };
        if (!agenda)
            return Fit(asks, FirstRound);
        if (recall)
            asks.Add(new(AskKind.Recall, Target: null, Questions: 1));
        asks.AddRange(openQuestions.Take(MostQuestions).Select(q => new PlannedAsk(AskKind.Question, q, 1)));
        asks.AddRange((settle ?? []).Take(MostSettle).Select(c => new PlannedAsk(AskKind.Settle, c, 1)));
        asks.AddRange(briefItems.Take(MostBrief).Select(b => new PlannedAsk(AskKind.Brief, b, 1)));
        var sectionAsks = sections.Take(MostSections).Select(s => new PlannedAsk(AskKind.Section, s, 1)).ToList();
        var reserve = Math.Min(SectionReserve, sectionAsks.Count);
        var before = Fit(asks, FirstRound - reserve);
        return [.. before, .. Fit(sectionAsks, FirstRound - before.Sum(a => a.Questions))];
    }

    /// <summary>The second round: who took on each new task, and each likely pair of a new decision and an earlier one.</summary>
    public static IReadOnlyList<PlannedAsk> Second(IReadOnlyList<string> newActions, IReadOnlyList<string> pairs, IReadOnlyList<string>? questions = null) =>
        Fit(
            [
                .. newActions.Take(MostOwners).Select(a => new PlannedAsk(AskKind.Owner, a, 1)),
                .. pairs.Take(MostPairs).Select(p => new PlannedAsk(AskKind.Reversal, p, 1)),
                .. (questions ?? []).Take(MostAnswers).Select(q => new PlannedAsk(AskKind.Answer, q, 2)),
            ],
            SecondRound
        );

    /// <summary>The asks in order, as long as they fit in <paramref name="budget"/> questions.</summary>
    public static IReadOnlyList<PlannedAsk> Fit(IEnumerable<PlannedAsk> asks, int budget)
    {
        var taken = new List<PlannedAsk>();
        var used = 0;
        foreach (var ask in asks)
        {
            if (used + ask.Questions > budget)
                break;
            taken.Add(ask);
            used += ask.Questions;
        }
        return taken;
    }
}
