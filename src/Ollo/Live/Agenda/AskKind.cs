namespace Ollo.Live.Agenda;

/// <summary>The live checks, in the order a tick gives them its budget (<see cref="LivePlan"/>).</summary>
public enum AskKind
{
    /// <summary>TagLive: decision, task, open question? (three questions)</summary>
    Tag,

    /// <summary>SpotRecall: does this refer to an earlier meeting?</summary>
    Recall,

    /// <summary>FollowQuestion: answered, still open or dropped? (per open question)</summary>
    Question,

    /// <summary>Settle: which of its answers did the room agree on, if any? (per question a source waits on, on a context card)</summary>
    Settle,

    /// <summary>FollowUpItem: done, progressed, blocked or not mentioned? (per Brief item)</summary>
    Brief,

    /// <summary>MatchSection: does this say something for the section? (per section of the meeting's type)</summary>
    Section,

    /// <summary>FindOwner: who took it on? (per task just found; second round)</summary>
    Owner,

    /// <summary>CompareDecisions: does it reverse this earlier decision? (per likely pair; second round)</summary>
    Reversal,

    /// <summary>Answer: which card is this question about, and what about it? Then its sources are read again (per question just found; second round)</summary>
    Answer,
}
