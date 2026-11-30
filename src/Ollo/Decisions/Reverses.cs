using Trax.Core.Decisions;

namespace Ollo.Decisions;

/// <summary>Does a decision made today undo or change one made in an earlier meeting?</summary>
[Asks(
    "Does today's decision reverse, replace or contradict the earlier decision?",
    Yes = "Today's decision changes or undoes what was decided earlier.",
    No = "Today's decision agrees with it, adds to it, or is about something else."
)]
public sealed class Reverses;
