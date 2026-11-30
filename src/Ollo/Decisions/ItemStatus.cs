using System.ComponentModel;
using Trax.Core.Decisions;

namespace Ollo.Decisions;

/// <summary>What a later meeting says about an action item from an earlier one.</summary>
[Asks("This action item was agreed in an earlier meeting. What does the excerpt from today's meeting say about it?")]
public enum ItemStatus
{
    [Description("Someone says it is done, finished, sent or delivered.")]
    Done,

    [Description("Someone reports progress on it, but it is not finished.")]
    Progressed,

    [Description("Someone says it is stuck, waiting on something, or cannot be done.")]
    Blocked,

    [Description("The excerpt does not talk about this item.")]
    NotMentioned,
}
