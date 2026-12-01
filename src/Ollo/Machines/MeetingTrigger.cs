namespace Ollo.Machines;

/// <summary>The commands a meeting accepts. Each one is fired by a train, as the system, after the caller's role is checked.</summary>
public enum MeetingTrigger
{
    /// <summary>Sync: the announced file is in the intake folder and its hash matches.</summary>
    Arrived,

    /// <summary>User: run Transcribe again after a failure or a cancel.</summary>
    Retry,

    /// <summary>Health (automatically, once transcribed and the model is up) or user (again): summarize the transcript.</summary>
    Summarize,

    /// <summary>User: drop the meeting.</summary>
    Discard,

    /// <summary>Sync: brought back from its Obsidian note, summarized (the note's summary and transcript are written first).</summary>
    Restore,

    /// <summary>Sync: brought back from a note that has a transcript but no summary yet; it is summarized next.</summary>
    RestoreTranscript,

    /// <summary>Sync or user: Arrived or Retry while the speech tools are missing, so the meeting waits for them.</summary>
    WaitForTools,

    /// <summary>Health: the speech tools are here now; transcribe a meeting that waited for them.</summary>
    ToolsReady,
}
