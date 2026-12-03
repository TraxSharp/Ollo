namespace Ollo.Live.Agenda;

/// <summary>
/// The live agenda: the <c>agenda</c> of every live answer (<c>POST /live/{id}/audio</c>, <c>GET /live/{id}/lines</c>,
/// <c>POST /live/{id}/agenda…</c>), beside <c>lines</c>, <c>flags</c> and <c>gist</c>. The server owns it; the page's live
/// view only shows it and sends what you do. Its TypeScript twin is <c>web/src/recorder/agenda.ts</c>,
/// and the two change together.
/// </summary>
/// <remarks>
/// Every list holds only what you haven't dismissed, oldest first unless it says otherwise, with your word corrections
/// applied to its text. With the agenda off (<see cref="On"/> false) the lists are empty and nothing is asked.
/// </remarks>
public sealed record LiveAgendaView
{
    /// <summary>Whether the live checks run for this recording (the page's Settings, on by default).</summary>
    public required bool On { get; init; }

    /// <summary>Whether <see cref="LiveTalk.Note"/> is given (the page's Settings, on by default).</summary>
    public required bool TalkNotes { get; init; }

    /// <summary>The project the Brief is for, or null.</summary>
    public string? ProjectKey { get; init; }

    /// <summary>The meeting type's key, or null for General (no sections).</summary>
    public string? MeetingType { get; init; }

    /// <summary>When the calendar event ends, when the page knows it.</summary>
    public DateTimeOffset? EndsAt { get; init; }

    /// <summary>Time to wrap up: "Wrap up" was pressed, or the event ends within 5 minutes. "Not discussed yet" is then emphasised.</summary>
    public required bool WrapUp { get; init; }

    /// <summary>Questions raised live (kind <c>question</c>): open ones first, then answered and dropped ones, latest first.</summary>
    public required IReadOnlyList<AgendaItem> Questions { get; init; }

    /// <summary>The Brief's open action items (kind <c>brief</c>): open, progressed and blocked first, done ones last.</summary>
    public required IReadOnlyList<AgendaItem> Brief { get; init; }

    /// <summary>Tasks taken on live (kind <c>action</c>), each with who took it on.</summary>
    public required IReadOnlyList<AgendaItem> Actions { get; init; }

    /// <summary>Decisions made live (kind <c>decision</c>).</summary>
    public required IReadOnlyList<AgendaItem> Decisions { get; init; }

    /// <summary>The meeting type's sections, in its order, each with what was said for it (kind <c>section</c>). Empty for General.</summary>
    public required IReadOnlyList<AgendaSection> Sections { get; init; }

    /// <summary>Cards from earlier meetings (kinds <c>recall</c> and <c>reversal</c>), latest first.</summary>
    public required IReadOnlyList<AgendaItem> Recalls { get; init; }

    /// <summary>Issues and pull requests named in the meeting (kind <c>context</c>), latest first, with what the context sources know.</summary>
    public required IReadOnlyList<AgendaItem> Context { get; init; }

    /// <summary>Brief items never mentioned and questions still open: the same items as in their lists, shown at the bottom.</summary>
    public required IReadOnlyList<AgendaItem> NotDiscussed { get; init; }

    /// <summary>
    /// What waits on you in the context sources (reviews, your failing pull requests, assigned issues, questions), read
    /// at the start, before anyone speaks; each marked discussed once its reference is named. Empty in a project that keeps
    /// its meetings local.
    /// </summary>
    public required IReadOnlyList<AgendaWaiting> Waiting { get; init; }

    /// <summary>You and the call side so far; null with the agenda off.</summary>
    public LiveTalk? Talk { get; init; }

    /// <summary>The last "Catch me up", once asked; null before.</summary>
    public LiveCatchUp? CatchUp { get; init; }
}
