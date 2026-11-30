using Trax.Core.Decisions;

namespace Ollo.Decisions;

/// <summary>Does a meeting belong in a project, judged by the project's recent meetings?</summary>
[Asks(
    "Does this meeting belong in the project, judging by what the project's recent meetings were about?",
    Yes = "The meeting is about the same work, people or topics as the project's meetings.",
    No = "The meeting is about something else."
)]
public sealed class BelongsTo;
