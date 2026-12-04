namespace Ollo.Summaries;

/// <summary>
/// Which of a meeting's decisions and action items were said about an issue or pull request it named: those whose
/// cited turns are within <see cref="Turns"/> turns of a mention. Shared by <c>meetings_about</c> and the live cards'
/// past (<see cref="Ollo.Live.LivePast"/>).
/// </summary>
public static class MentionNear
{
    /// <summary>How many turns either side of a mention an item's cited turns may be, to count as said about it.</summary>
    public const int Turns = 2;

    /// <summary>Whether an item's cited turns are within <see cref="Turns"/> of a mention.</summary>
    public static bool Close(Evidence? evidence, IReadOnlySet<int> mentioned) =>
        evidence is { Turns.Count: > 0 } e && e.Turns.Any(t => mentioned.Any(m => Math.Abs(t - m) <= Turns));
}
