namespace Ollo.Obsidian;

/// <summary>What you can change in a meeting's note in Obsidian, as read back from it.</summary>
public sealed record NoteEdit
{
    public string? Title { get; init; }

    /// <summary>The <c>date</c> property; null when it is missing or not a date.</summary>
    public DateTimeOffset? RecordedAt { get; init; }

    /// <summary>The project's name, from <c>project: "[[Name]]"</c>; null for none.</summary>
    public string? ProjectName { get; init; }

    public IReadOnlyList<string> Tags { get; init; } = [];

    /// <summary>The My notes section, without Obsidian comments.</summary>
    public string? MyNotes { get; init; }

    /// <summary>The ticked action items, by their text.</summary>
    public IReadOnlyList<string> Done { get; init; } = [];
}
