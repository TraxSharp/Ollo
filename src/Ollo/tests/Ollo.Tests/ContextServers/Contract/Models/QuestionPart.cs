namespace Ollo.Tests.ContextServers.Contract.Models;

public record QuestionPart
{
    public required string Text { get; init; }

    public string? Header { get; init; }

    public required bool MultiSelect { get; init; }

    public required global::System.Collections.Generic.IReadOnlyList<global::Ollo.Tests.ContextServers.Contract.Models.Option> Options { get; init; }
}
