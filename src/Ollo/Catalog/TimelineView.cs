namespace Ollo.Catalog;

public sealed record TimelineView
{
    /// <summary>Newest first, by when each was recorded (or announced, when that is not known).</summary>
    public required IReadOnlyList<TimelineMeeting> Meetings { get; init; }

    public required IReadOnlyList<ProjectView> Projects { get; init; }

    /// <summary>The model link: Unknown, Available, Busy or Unavailable (the model server is off).</summary>
    public required string Model { get; init; }

    /// <summary>The notes vault's sync with GitHub.</summary>
    public required VaultView Vault { get; init; }
}
