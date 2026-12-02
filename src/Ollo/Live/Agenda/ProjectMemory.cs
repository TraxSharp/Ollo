using Ollo.Trains.Brief;

namespace Ollo.Live.Agenda;

/// <summary>
/// What the live agenda knows of the recording's project, read once when the project is picked: the Brief (its open
/// action items are ticked off live), the decisions of its last three meetings (for the reversal check), and the
/// decisions and action items of its last ten (for recall).
/// </summary>
public sealed record ProjectMemory(string ProjectKey, BriefView Brief, IReadOnlyList<RememberedItem> Decisions, IReadOnlyList<RememberedItem> Items)
{
    public static readonly ProjectMemory None = new("", new BriefView { OpenItems = [], Decisions = [] }, [], []);
}
