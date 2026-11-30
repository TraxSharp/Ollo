namespace Ollo.Trains.Notes;

public sealed record ExportNotesOutput
{
    /// <summary>How many notes this run offered (new, or changed since the last version).</summary>
    public int Offered { get; init; }
}
