using Trax.Core.Decisions;

namespace Ollo.Decisions;

/// <summary>Live: do the newest lines refer back to an earlier meeting, or to something decided or promised before?</summary>
[Asks(
    "Do the last lines of this meeting excerpt refer to an earlier meeting, or to a decision or a commitment made before today?",
    Yes = "The speakers bring up what was said, decided or promised in an earlier meeting.",
    No = "The last lines are only about today's discussion."
)]
public sealed class RefersToEarlier;
