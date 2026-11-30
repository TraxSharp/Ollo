namespace Ollo.Summaries;

/// <summary>A follow-up someone agreed to: the speaker label or name used in the meeting ("You" for the recorder), or "Unassigned".</summary>
public sealed record ActionItem
{
    public string Owner { get; init; } = "Unassigned";

    public string Task { get; init; } = "";

    /// <summary>Where it comes from in the transcript. Null on older summaries.</summary>
    public Evidence? Evidence { get; init; }
}
