using System.ComponentModel.DataAnnotations;
using System.Text.Json.Nodes;
using Trax.StateMachine;
using Trax.StateMachine.Persistence;
using static Trax.StateMachine.Rules;

namespace Ollo.Machines;

public static class EntryLimits
{
    public const int Title = 120;
    public const int Tags = 20;
    public const int Tag = 30;
    public const int Notes = 20_000;
    public const int Done = 100;
}
