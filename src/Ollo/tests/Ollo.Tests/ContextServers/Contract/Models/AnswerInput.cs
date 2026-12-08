namespace Ollo.Tests.ContextServers.Contract.Models;

public record AnswerInput
{
    public required string IdempotencyKey { get; init; }

    public required string Question { get; init; }

    /// <summary>One per part, in order, or one for a question of one thing.</summary>
    public required global::System.Collections.Generic.IReadOnlyList<global::Ollo.Tests.ContextServers.Contract.Models.PartAnswer> Answers { get; init; }
}
