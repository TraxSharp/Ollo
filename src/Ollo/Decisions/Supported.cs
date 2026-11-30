using Trax.Core.Decisions;

namespace Ollo.Decisions;

/// <summary>Does what the transcript says back up one decision or action item in the notes?</summary>
[Asks(
    "Does the transcript excerpt show that this item from the meeting's notes was actually decided or agreed?",
    Yes = "The excerpt shows it was decided or agreed, as the item says.",
    No = "The excerpt does not show it, or says something different."
)]
public sealed class Supported;
