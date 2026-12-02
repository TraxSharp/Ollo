namespace Ollo.Live.Agenda;

/// <summary>
/// Talk time: seconds of speech so far on your side and the call's, as the live lines measure it, and their shares
/// (0 to 1, adding up to 1; both 0 before anyone spoke). No model.
/// </summary>
public sealed record LiveTalk(double You, double Call, double YouShare, double CallShare)
{
    /// <summary>A quiet note when you have talked 3 minutes or more since the call side last spoke; null otherwise, or with talk notes off.</summary>
    public string? Note { get; init; }
}
