using Trax.Core.Decisions;

namespace Ollo.Decisions;

/// <summary>Live: do the newest lines say something that belongs under one section of the meeting type's notes?</summary>
[Asks(
    "This meeting's notes have the section named in the data, for what its description says. Do the last lines of the meeting excerpt say something that belongs in that section?",
    Yes = "The last lines say something that belongs in the section.",
    No = "Nothing in the last lines belongs in the section."
)]
public sealed class SaysForSection;
