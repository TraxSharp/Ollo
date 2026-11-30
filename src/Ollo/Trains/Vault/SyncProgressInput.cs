namespace Ollo.Trains.Vault;

/// <summary>
/// A step of the sync the page asked for: <c>started</c>, <c>finished</c> (with what it did) or <c>failed</c>. Everything but
/// the id and step is optional (nullable, so GraphQL does not require it), as each step sends only its own fields.
/// </summary>
public sealed record SyncProgressInput
{
    /// <summary>The request's id, from <c>notes/sync.request</c>; refused as <c>STALE</c> for any other.</summary>
    public required string RequestId { get; init; }

    public required string Step { get; init; }

    public string? Head { get; init; }

    public int? Pulled { get; init; }

    public int? Pushed { get; init; }

    public IReadOnlyList<string>? Conflicts { get; init; }

    public IReadOnlyList<string>? Changed { get; init; }

    public int? ChangedFiles { get; init; }

    /// <summary>For <c>failed</c>: the end of git's output.</summary>
    public string? Error { get; init; }
}
