using System.ComponentModel.DataAnnotations;
using System.Text.Json.Nodes;
using Trax.StateMachine;
using Trax.StateMachine.Persistence;
using static Trax.StateMachine.Rules;

namespace Ollo.Machines;

public enum EntryState
{
    Filed,
    Archived,

    /// <summary>The meeting was discarded: the entry keeps only its key, and nothing changes it any more.</summary>
    Forgotten,
}
