namespace Ollo.Catalog;

public sealed record TimelineView
{
    /// <summary>Newest first, by when each was recorded (or announced, when that is not known).</summary>
    public required IReadOnlyList<TimelineMeeting> Meetings { get; init; }

    public required IReadOnlyList<ProjectView> Projects { get; init; }

    /// <summary>The model link: Unknown, Available, Busy or Unavailable (the model server is off).</summary>
    public required string Model { get; init; }

    /// <summary>The chat, decision and embedding models, and whether the model server lists each.</summary>
    public IReadOnlyList<Summaries.ModelView> Models { get; init; } = [];

    /// <summary>
    /// The speech tools and models transcription needs are here: always in the image; on a Mac, once the app has
    /// downloaded them. Without them, a recording waits in WaitingForTools.
    /// </summary>
    public bool SpeechToolsReady { get; init; } = true;

    /// <summary>The notes vault's sync with its git remote.</summary>
    public required VaultView Vault { get; init; }
}
