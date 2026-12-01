namespace Ollo.Trains.Restore;

public sealed record RestoreMeetingOutput
{
    /// <summary>The transcript's lines (one per turn).</summary>
    public int Lines { get; init; }
}
