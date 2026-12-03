using System.Diagnostics.CodeAnalysis;

namespace Ollo.Context;

/// <summary>
/// A repository a source knows, which a meeting may name; <see cref="Spoken"/> adds names people say for it. Two are
/// the same repository when their owner and name are, whatever they are called.
/// </summary>
public sealed record KnownRepository(string Owner, string Repo)
{
    public string Repository => $"{Owner}/{Repo}";

    /// <summary>Names people say for it besides its own ("widgets app"), from the source.</summary>
    public IReadOnlyList<string> Spoken { get; init; } = [];

    public bool Equals([NotNullWhen(true)] KnownRepository? other) =>
        other is not null && string.Equals(Owner, other.Owner, StringComparison.Ordinal) && string.Equals(Repo, other.Repo, StringComparison.Ordinal);

    public override int GetHashCode() => HashCode.Combine(Owner, Repo);
}
