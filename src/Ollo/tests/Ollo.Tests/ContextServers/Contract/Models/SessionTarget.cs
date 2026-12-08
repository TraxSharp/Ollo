namespace Ollo.Tests.ContextServers.Contract.Models;

public record SessionTarget
{
    public required global::Ollo.Tests.ContextServers.Contract.Models.TargetType Type { get; init; }

    public required string Id { get; init; }

    public required string Title { get; init; }

    /// <summary>The thread's last comment, the section's text (cut by the server), the question's detail.</summary>
    public required string Text { get; init; }

    /// <summary>open, or the server's word for settled.</summary>
    public required string State { get; init; }

    public required global::System.Collections.Generic.IReadOnlyList<global::Ollo.Tests.ContextServers.Contract.Models.Option> Options { get; init; }

    public required global::System.Collections.Generic.IReadOnlyList<global::Ollo.Tests.ContextServers.Contract.Models.QuestionPart> Parts { get; init; }
}
