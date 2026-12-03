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

    /// <summary>Ticks or unticks one action item (on the page, or a follow-up found done).</summary>
    TickDone,

    /// <summary>Health: adds the summarizer's topic tags you have not seen before.</summary>
    AutoTag,

    /// <summary>Names the transcript's speakers.</summary>
    NameSpeakers,

    /// <summary>Sets your notes at moments in the meeting.</summary>
    SetMarks,

    /// <summary>Adds notes at moments to the ones there (the recorder's, made while recording).</summary>
    AddMarks,

    /// <summary>Keeps or dismisses one of the summary's items after the meeting.</summary>
    SetReviewed,

    /// <summary>Sets the meeting's type, which shapes its next summary (or clears it, to follow the project's).</summary>
    SetType,

    /// <summary>The meeting was discarded: everything you wrote about it goes.</summary>
    Forget,

    /// <summary>Records one action item or decision filed out of the meeting (an issue, an idea…), and where it went.</summary>
    RecordFiled,
}
