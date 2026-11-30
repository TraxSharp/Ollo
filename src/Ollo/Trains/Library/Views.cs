using Ollo.Summaries;

namespace Ollo.Trains.Library;

internal static class Views
{
    public static IReadOnlyList<DecisionView> Decisions(MeetingNotes n) =>
        n.Decisions.Select((d, i) => new DecisionView { Text = d, At = n.EvidenceOfDecision(i)?.At, Maybe = n.EvidenceOfDecision(i)?.Maybe == true }).ToList();
}
