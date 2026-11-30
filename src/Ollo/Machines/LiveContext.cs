using System.ComponentModel.DataAnnotations;

namespace Ollo.Machines;

public sealed record LiveContext
{
    /// <summary>The page's recording id (32 hex digits), which the session is keyed by.</summary>
    [MinLength(32)]
    [MaxLength(32)]
    public string Id { get; init; } = "";
}
