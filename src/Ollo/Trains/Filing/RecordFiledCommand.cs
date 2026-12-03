using Ollo.Machines;

namespace Ollo.Trains.Filing;

/// <summary>One of a meeting's action items or decisions, filed out of it, and where it went.</summary>
public sealed record RecordFiledCommand
{
    public required string Sha256 { get; init; }

    public required FiledItem Filed { get; init; }
}
