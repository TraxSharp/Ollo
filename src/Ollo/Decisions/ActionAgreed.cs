using Trax.Core.Decisions;

namespace Ollo.Decisions;

/// <summary>Live: did someone take on a task in the last few lines?</summary>
[Asks(
    "In the last lines of this meeting excerpt, did someone agree to do a specific task, or get asked to and accept?",
    Yes = "Someone takes on a concrete follow-up task.",
    No = "No one takes on a task in the last lines."
)]
public sealed class ActionAgreed;
