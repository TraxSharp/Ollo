namespace Ollo.Tests.ContextServers.Contract.Briefs.Brief;

/// <summary>The arguments of Query.brief.</summary>
public record BriefInput
{
    public global::System.Collections.Generic.IReadOnlyList<string>? Repositories { get; init; }
}
