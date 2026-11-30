using System.ComponentModel.DataAnnotations;

namespace Ollo.Machines;

/// <summary>The note offered last: its version, the SHA-256 of its text (the Mac checks what it copied), and its file name.</summary>
public sealed record NoteContext
{
    [MinLength(64)]
    [MaxLength(64)]
    public string Sha256 { get; init; } = "";

    public int Version { get; init; }

    [MinLength(64)]
    [MaxLength(64)]
    public string Hash { get; init; } = "";

    [MinLength(1)]
    [MaxLength(200)]
    public string FileName { get; init; } = "";
}
