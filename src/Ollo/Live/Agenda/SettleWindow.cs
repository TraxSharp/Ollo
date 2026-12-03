namespace Ollo.Live.Agenda;

/// <summary>What the model reads to say whether a meeting settled a source's question: the question, and the newest lines.</summary>
public sealed record SettleWindow
{
    public required string Question { get; init; }

    public required string Before { get; init; }

    public required string LastLines { get; init; }
}
