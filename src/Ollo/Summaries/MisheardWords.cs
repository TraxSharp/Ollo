namespace Ollo.Summaries;

/// <summary>A word or phrase the summarizer thinks speech recognition got wrong, and in which turn.</summary>
public sealed record MisheardWords
{
    public string Heard { get; init; } = "";

    public string Meant { get; init; } = "";

    public int Turn { get; init; }
}
