using System.Globalization;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace Ollo.Live.Agenda;

/// <summary>
/// What <c>POST /live/{id}/agenda</c> changes: only the properties sent. <c>on</c> and <c>talkNotes</c> (true or
/// false), <c>projectKey</c> and <c>meetingType</c> (a key, or null for none), <c>endsAt</c> (an ISO 8601 time, or
/// null), <c>wrapUp</c> (true or false), <c>event</c> (the calendar event's <c>title</c> and <c>attendees</c>' names, or
/// null).
/// </summary>
public sealed partial record AgendaSettings
{
    public bool? On { get; init; }

    public bool? TalkNotes { get; init; }

    public bool SetsProject { get; init; }

    public string? ProjectKey { get; init; }

    public bool SetsType { get; init; }

    public string? MeetingType { get; init; }

    public bool SetsEnd { get; init; }

    public DateTimeOffset? EndsAt { get; init; }

    public bool? WrapUp { get; init; }

    public bool SetsEvent { get; init; }

    public MeetingEvent? Event { get; init; }

    /// <summary>The settings in <paramref name="body"/>, or null when one is out of shape.</summary>
    public static AgendaSettings? Read(JsonObject body)
    {
        bool? Flag(string name, out bool bad)
        {
            bad = false;
            if (!body.TryGetPropertyValue(name, out var node) || node is null)
                return null;
            if (node is JsonValue v && v.TryGetValue<bool>(out var b))
                return b;
            bad = true;
            return null;
        }

        var on = Flag("on", out var badOn);
        var talk = Flag("talkNotes", out var badTalk);
        var wrap = Flag("wrapUp", out var badWrap);
        var (setsProject, project, badProject) = Key(body, "projectKey");
        var (setsType, type, badType) = Key(body, "meetingType");
        var (setsEnd, end, badEnd) = Time(body, "endsAt");
        var (setsEvent, meeting, badEvent) = ReadEvent(body);
        if (badOn || badTalk || badWrap || badProject || badType || badEnd || badEvent)
            return null;
        return new AgendaSettings
        {
            On = on, TalkNotes = talk, WrapUp = wrap, SetsProject = setsProject, ProjectKey = project, SetsType = setsType, MeetingType = type,
            SetsEnd = setsEnd, EndsAt = end, SetsEvent = setsEvent, Event = meeting,
        };
    }

    /// <summary><c>event</c>: null, or <c>{ title, attendees: [names] }</c> within <see cref="MeetingEvent"/>'s bounds.</summary>
    private static (bool Sets, MeetingEvent? Value, bool Bad) ReadEvent(JsonObject body)
    {
        if (!body.TryGetPropertyValue("event", out var node))
            return (false, null, false);
        if (node is null)
            return (true, null, false);
        if (node is not JsonObject e || e["title"] is not JsonValue t || !t.TryGetValue<string>(out var title) || title.Length > MeetingEvent.LongestTitle
            || e["attendees"] is not JsonArray list || list.Count > MeetingEvent.MostAttendees)
            return (false, null, true);
        var names = new List<string>();
        foreach (var a in list)
        {
            if (a is not JsonValue v || !v.TryGetValue<string>(out var name) || name.Length > MeetingEvent.LongestName)
                return (false, null, true);
            if (!string.IsNullOrWhiteSpace(name))
                names.Add(name.Trim());
        }
        return (true, new MeetingEvent(title.Trim(), names), false);
    }

    private static (bool Sets, string? Value, bool Bad) Key(JsonObject body, string name)
    {
        if (!body.TryGetPropertyValue(name, out var node))
            return (false, null, false);
        if (node is null)
            return (true, null, false);
        if (node is JsonValue v && v.TryGetValue<string>(out var s))
            return s.Length == 0 ? (true, null, false) : KeyShape.IsMatch(s) ? (true, s, false) : (false, null, true);
        return (false, null, true);
    }

    private static (bool Sets, DateTimeOffset? Value, bool Bad) Time(JsonObject body, string name)
    {
        if (!body.TryGetPropertyValue(name, out var node))
            return (false, null, false);
        if (node is null)
            return (true, null, false);
        return node is JsonValue v && v.TryGetValue<string>(out var s) && s.Length <= 40
            && DateTimeOffset.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var at)
            ? (true, at, false)
            : (false, null, true);
    }

    [GeneratedRegex(@"^[\p{L}\p{N}_.-]{1,100}$", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex KeyShape { get; }
}
