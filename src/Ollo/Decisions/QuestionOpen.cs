using Trax.Core.Decisions;

namespace Ollo.Decisions;

/// <summary>Live: was a question raised in the last few lines and left without an answer?</summary>
[Asks(
    "In the last lines of this meeting excerpt, was an important question raised that nobody answered?",
    Yes = "A real question is left open, to come back to later.",
    No = "Every question in the last lines was answered, or none was asked."
)]
public sealed class QuestionOpen;
