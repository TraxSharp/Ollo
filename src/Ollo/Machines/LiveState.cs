namespace Ollo.Machines;

/// <summary>Where one live-transcription session is: open while the page records, then ended.</summary>
public enum LiveState
{
    /// <summary>The page is recording and sending audio; lines come back as people finish speaking.</summary>
    Live,

    /// <summary>The page stopped, or the session was left open for six hours.</summary>
    Ended,
}
