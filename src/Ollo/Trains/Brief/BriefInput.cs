namespace Ollo.Trains.Brief;

public sealed record BriefInput
{
    /// <summary>The project the meeting about to start belongs to.</summary>
    public required string ProjectKey { get; init; }
}
