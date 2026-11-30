using System.ComponentModel.DataAnnotations;

namespace Ollo.Machines;

/// <summary>
/// One shape for every state, so no move has to drop a field. The transcript's numbers are null until
/// Transcribe has run. Pointers only: the audio and the transcript are files named by <see cref="Sha256"/>.
/// </summary>
public sealed record MeetingContext
{
    [MinLength(1)]
    public string FileName { get; init; } = "";

    public long SizeBytes { get; init; }

    [MinLength(64)]
    [MaxLength(64)]
    public string Sha256 { get; init; } = "";

    public double? AudioSeconds { get; init; }

    public int? Speakers { get; init; }

    public int? Chunks { get; init; }

    /// <summary>The summary's one-sentence gist, for the timeline. The summary itself is <c>summaries/&lt;sha256&gt;.json</c>.</summary>
    public string? Gist { get; init; }

    /// <summary>
    /// Made by the page's recorder: the left channel is the user's microphone and the right is the call, so a turn
    /// that is loud on the left is labelled "You". False or absent for files from the sync job; absent on meetings from
    /// before the recorder, so it is optional (a required field there failed them as INVALID_CONTEXT).
    /// </summary>
    public bool? YouOnLeft { get; init; }
}
