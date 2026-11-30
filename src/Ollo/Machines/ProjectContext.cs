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
}
