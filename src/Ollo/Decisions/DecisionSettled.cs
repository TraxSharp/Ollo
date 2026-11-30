using Trax.Core.Decisions;

namespace Ollo.Decisions;

/// <summary>Live: was something decided in the last few lines?</summary>
[Asks(
    "Was a decision made in the last lines of this meeting excerpt?",
    Yes = "The speakers settle on a choice or a plan in the last lines.",
    No = "Nothing is settled in the last lines: discussion, questions or small talk."
)]
public sealed class DecisionSettled;
