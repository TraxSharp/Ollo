namespace Ollo.Trains.Library;

public sealed record SetKeepLocalCommand
{
    /// <summary>The project's key.</summary>
    public required string Key { get; init; }

    /// <summary>True: its meetings never go to the cloud model. False: they may, when one is on.</summary>
    public required bool KeepLocal { get; init; }
}
