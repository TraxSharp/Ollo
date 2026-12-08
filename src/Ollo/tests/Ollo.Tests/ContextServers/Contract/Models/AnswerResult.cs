namespace Ollo.Tests.ContextServers.Contract.Models;

public record AnswerResult
{
    /// <summary>ANSWERED, or STALE when the question changed or was answered meanwhile (Ollo reads the item again).</summary>
    public required global::Ollo.Tests.ContextServers.Contract.Models.SendOutcome Outcome { get; init; }

    public global::Ollo.Tests.ContextServers.Contract.Models.Problem? Problem { get; init; }
}
