namespace Ollo.Context;

/// <summary>
/// An action item or a decision to file out of a meeting: what it says, who took it on, the lines it was said in, and
/// the meeting (its title and day), never the transcript. <see cref="How"/> and <see cref="Target"/> are the option
/// picked (<see cref="IFilesWork.Offers"/>).
/// </summary>
public sealed record WorkToFile
{
    /// <summary><see cref="WorkKinds.Action"/> or <see cref="WorkKinds.Decision"/>.</summary>
    public required string Kind { get; init; }

    /// <summary>The task, or the decision, as the notes (or the live agenda) put it.</summary>
    public required string Text { get; init; }

    /// <summary>An action's owner, by name, when it is known.</summary>
    public string? Owner { get; init; }

    /// <summary>The lines it was said in, quoted as they are: a few at most.</summary>
    public IReadOnlyList<string> Evidence { get; init; } = [];

    /// <summary>The meeting's title.</summary>
    public required string Meeting { get; init; }

    /// <summary>When the meeting was.</summary>
    public required DateTimeOffset Date { get; init; }

    /// <summary>The title it is sent with, for an option that has one (<see cref="FilingOption.Titled"/>).</summary>
    public string Title { get; init; } = "";

    /// <summary>The option's <see cref="FilingOption.How"/>.</summary>
    public string How { get; init; } = "";

    public FilingTarget Target { get; init; } = new();
}
