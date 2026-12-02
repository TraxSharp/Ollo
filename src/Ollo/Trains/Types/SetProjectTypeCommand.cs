namespace Ollo.Trains.Types;

public sealed record SetProjectTypeCommand
{
    /// <summary>The project's key.</summary>
    public required string Key { get; init; }

    /// <summary>The type its meetings get by default; null or empty for General.</summary>
    public string? Type { get; init; }
}
