using System.ComponentModel.DataAnnotations;

namespace Ollo.Machines;

public sealed record ModelLinkContext
{
    /// <summary>The model identifier the link is about.</summary>
    [MinLength(1)]
    public string Model { get; init; } = "";
}
