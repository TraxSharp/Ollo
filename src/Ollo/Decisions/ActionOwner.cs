using System.ComponentModel;
using Trax.Core.Decisions;

namespace Ollo.Decisions;

/// <summary>Live: who took on the task in the lines where one was taken on.</summary>
[Asks("Someone took on a task in these lines of a meeting. \"You\" is the person recording it; \"Call\" is everyone else. Who took the task on?")]
public enum ActionOwner
{
    [Description("The person recording (the lines marked You) takes the task on.")]
    You,

    [Description("Someone on the call (the lines marked Call) takes the task on.")]
    SomeoneElse,

    [Description("It is not clear who takes the task on.")]
    Unclear,
}
