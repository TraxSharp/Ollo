using System.ComponentModel.DataAnnotations;
using System.Text.Json.Nodes;
using Trax.StateMachine;
using Trax.StateMachine.Persistence;
using static Trax.StateMachine.Rules;

namespace Ollo.Machines;

public enum EntryTrigger
{
    Edit,
    Archive,
    Restore,

    /// <summary>Sets which action items are done (ticked in Obsidian).</summary>
    SetDone,

    /// <summary>Health: adds the summarizer's topic tags you have not seen before.</summary>
    AutoTag,

    /// <summary>Names the transcript's speakers.</summary>
    NameSpeakers,

    /// <summary>Sets your notes at moments in the meeting.</summary>
    SetMarks,

    /// <summary>Sets which of the summary's items you kept or dismissed after the meeting.</summary>
    SetReviewed,
}
