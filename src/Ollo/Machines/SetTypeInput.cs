using System.ComponentModel.DataAnnotations;

namespace Ollo.Machines;

/// <summary>
/// What <see cref="EntryTrigger.SetType"/> and <see cref="ProjectTrigger.SetType"/> carry: a meeting type's key, or
/// null for none (a meeting then follows its project, and a project's meetings are General).
/// </summary>
public sealed record SetTypeInput
{
    [MaxLength(MeetingTypesMachine.LongestKey)]
    public string? Type { get; init; }
}
