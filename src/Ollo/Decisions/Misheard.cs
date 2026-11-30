using Trax.Core.Decisions;

namespace Ollo.Decisions;

/// <summary>Did speech recognition write one word or phrase in a line where the speaker said another?</summary>
[Asks(
    "Speech recognition wrote this line. Did the speaker most likely say the suggested name or term where it wrote the heard words?",
    Yes = "The heard words are a mishearing of the suggested name or term.",
    No = "The heard words are right as written, or the suggestion does not fit the line."
)]
public sealed class Misheard;
