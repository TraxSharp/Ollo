namespace Ollo.Machines;

/// <summary>Where one recording is. The state is the only record of it; nothing else tracks a meeting.</summary>
public enum MeetingState
{
    /// <summary>The Mac's sync job announced the file; the app has not been told it landed.</summary>
    Announced,

    /// <summary>The Transcribe train is running: hash check, WAV, speakers, words.</summary>
    Transcribing,

    /// <summary>A speaker-labelled transcript exists; the health train summarizes it once the model is up.</summary>
    Transcribed,

    /// <summary>The Summarize train is running: the transcript through the local model.</summary>
    Summarizing,

    /// <summary>A summary exists. Summarize again from here makes a new one.</summary>
    Summarized,

    /// <summary>The Summarize run failed (the model went away, or answered with something unreadable).</summary>
    SummarizeFailed,

    /// <summary>The Transcribe run failed or was reaped. Retry enters <see cref="Transcribing"/> again.</summary>
    TranscribeFailed,

    /// <summary>The Transcribe run was cancelled from the console. Retry enters <see cref="Transcribing"/> again.</summary>
    Cancelled,

    /// <summary>The user discarded the meeting.</summary>
    Discarded,

    /// <summary>Brought back from its Obsidian note, with its summary: the Restore train checks its files, then Summarized.</summary>
    Restoring,

    /// <summary>Brought back from a note without a summary: then Transcribed, and the health train summarizes it.</summary>
    RestoringTranscript,

    /// <summary>
    /// The audio is here, but the speech tools are not (on a Mac, before they are downloaded): the health train starts
    /// the transcription once they are.
    /// </summary>
    WaitingForTools,
}
