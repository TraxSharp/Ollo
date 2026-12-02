using System.ComponentModel;
using Trax.Core.Decisions;

namespace Ollo.Decisions;

/// <summary>Live: what the newest lines of a meeting do with a question raised earlier in it.</summary>
[Asks("A question was raised earlier in this meeting. What do the newest lines do with it?")]
public enum QuestionFate
{
    [Description("Someone answers the question, or the speakers settle it.")]
    Answered,

    [Description("The question is still open: not answered yet, or not talked about in the newest lines.")]
    StillOpen,

    [Description("The speakers set the question aside on purpose: for later, for someone else, or as not worth answering.")]
    Dropped,
}
