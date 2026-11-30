namespace Ollo.Trains.Marks;

public sealed record MarkInput
{
    /// <summary>Seconds from the start of the recording.</summary>
    public required double At { get; init; }

    /// <summary>Plain text; links in it are shown as links.</summary>
    public required string Text { get; init; }
}
