namespace Ollo.Context;

/// <summary>
/// A live working session on an issue or pull request that a meeting may take part in (a context server's
/// <c>sessions</c>): an interview, a review, a spec being written. Its words are the server's, shown as given.
/// </summary>
public sealed record WorkSession
{
    /// <summary>Opaque: sent back unchanged.</summary>
    public required string Id { get; init; }

    /// <summary><c>interview</c>, <c>review</c>, <c>spec</c> or <c>other</c>.</summary>
    public required string Shape { get; init; }

    public required string Name { get; init; }

    public IReadOnlyList<string> People { get; init; } = [];

    public string? WaitsOn { get; init; }

    public string? Url { get; init; }

    public bool Joinable { get; init; }

    /// <summary>What a meeting can contribute to, once read (<c>GET /sessions/{id}</c>); empty in an item's list.</summary>
    public IReadOnlyList<SessionTarget> Targets { get; init; } = [];

    /// <summary>The shapes Ollo knows; any other is <c>other</c>.</summary>
    public static readonly IReadOnlySet<string> Shapes = new HashSet<string>(StringComparer.Ordinal) { "interview", "review", "spec", "other" };
}
