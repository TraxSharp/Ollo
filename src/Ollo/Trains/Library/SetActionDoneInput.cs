namespace Ollo.Trains.Library;

public sealed record SetActionDoneInput
{
    public required string Sha256 { get; init; }

    /// <summary>The action item's text, as the summary has it.</summary>
    public required string Task { get; init; }

    public required bool Done { get; init; }
}
