using System.ComponentModel.DataAnnotations;
using System.Text.Json.Nodes;
using Trax.StateMachine;
using Trax.StateMachine.Persistence;
using static Trax.StateMachine.Rules;

namespace Ollo.Machines;

public enum ProjectTrigger
{
    Rename,
    Archive,
    Restore,

    /// <summary>Sets the meeting type its meetings get by default.</summary>
    SetType,
}
