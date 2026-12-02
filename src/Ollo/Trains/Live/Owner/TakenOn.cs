namespace Ollo.Trains.Live.Owner;

/// <summary>What the decision model reads to tell who took on a task in a live meeting: the lines it was taken on in.</summary>
public sealed record TakenOn
{
    /// <summary>A few lines before, for who is talking to whom.</summary>
    public required string Before { get; init; }

    /// <summary>The lines the task was taken on in, each marked You or Call.</summary>
    public required string Lines { get; init; }
}
