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

    /// <summary>Keeps its meetings off the cloud model, or lets them go to it (Keep local).</summary>
    SetKeepLocal,
}
