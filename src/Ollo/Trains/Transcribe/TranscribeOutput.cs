namespace Ollo.Trains.Transcribe;

/// <summary>
/// What the Meeting machine keeps from a run: numbers, never the transcript. The transcript is a file named by the
/// hash (<c>transcripts/&lt;sha256&gt;.md</c> and <c>.json</c>).
/// </summary>
public sealed record TranscribeOutput
{
    public double AudioSeconds { get; init; }

    public int Speakers { get; init; }

    public int Chunks { get; init; }
}
