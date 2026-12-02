using System.ComponentModel.DataAnnotations;
using System.Text.Json.Nodes;
using Trax.StateMachine;
using Trax.StateMachine.Persistence;
using static Trax.StateMachine.Rules;

namespace Ollo.Machines;

public sealed record ProjectContext
{
    [MinLength(1)]
    [MaxLength(40)]
    public string Key { get; init; } = "";

    [MinLength(1)]
    [MaxLength(ProjectMachine.NameLength)]
    public string Name { get; init; } = "";

    /// <summary>The meeting type its meetings get unless one says otherwise (its key); null: General. Absent on older projects.</summary>
    [MaxLength(MeetingTypesMachine.LongestKey)]
    public string? MeetingType { get; init; }

    /// <summary>
    /// Its meetings never go to the cloud model: summaries, checks, Ask and the live agenda use the local model server,
    /// or wait for it. Absent on older projects (false).
    /// </summary>
    public bool? KeepLocal { get; init; }
}
