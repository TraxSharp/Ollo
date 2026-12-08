namespace Ollo.Tests.ContextServers.Contract.Models;

public record Question
{
    public required string Id { get; init; }

    public required string Asker { get; init; }

    public required string Text { get; init; }

    /// <summary>None: answered in words.</summary>
    public required global::System.Collections.Generic.IReadOnlyList<global::Ollo.Tests.ContextServers.Contract.Models.Option> Options { get; init; }

    /// <summary>Several things at once, answered together in this order.</summary>
    public required global::System.Collections.Generic.IReadOnlyList<global::Ollo.Tests.ContextServers.Contract.Models.QuestionPart> Parts { get; init; }
}
