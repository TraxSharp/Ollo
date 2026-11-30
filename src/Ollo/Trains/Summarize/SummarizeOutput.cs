namespace Ollo.Trains.Summarize;

/// <summary>What the Meeting machine keeps from a summary: its gist. The summary is <c>summaries/&lt;sha256&gt;.json</c>.</summary>
public sealed record SummarizeOutput
{
    public string Gist { get; init; } = "";

    public int Parts { get; init; }
}
