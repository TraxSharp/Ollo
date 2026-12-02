using System.Globalization;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace Ollo.Live.Agenda;

/// <summary>
/// What <c>POST /live/{id}/agenda</c> changes: only the properties sent. <c>on</c> and <c>talkNotes</c> (true or
/// false), <c>projectKey</c> and <c>meetingType</c> (a key, or null for none), <c>endsAt</c> (an ISO 8601 time, or
/// null), <c>wrapUp</c> (true or false).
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
        if (badOn || badTalk || badWrap || badProject || badType || badEnd)
            return null;
        return new AgendaSettings
        {
            On = on, TalkNotes = talk, WrapUp = wrap, SetsProject = setsProject, ProjectKey = project, SetsType = setsType, MeetingType = type,
            SetsEnd = setsEnd, EndsAt = end,
        };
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
