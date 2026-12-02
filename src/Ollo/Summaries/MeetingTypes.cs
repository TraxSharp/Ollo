using Ollo.Machines;

namespace Ollo.Summaries;

/// <summary>
/// The meeting types every copy of Ollo has, and how a meeting's type is found: the one chosen for the meeting, else its
/// project's, else General. General adds no sections, so its summary is the same as before types existed.
/// </summary>
public static class MeetingTypes
{
    public const string GeneralKey = "general";

    public static readonly MeetingType General = new() { Key = GeneralKey, Name = "General" };

    public static readonly IReadOnlyList<MeetingType> BuiltIn =
    [
        General,
        Type("one-on-one", "1:1",
            ("Topics", "each topic talked about, one line each, with where it landed"),
            ("Feedback", "feedback given either way: who to whom, and what"),
            ("Growth", "goals, skills or career talked about, and any support agreed")),
        Type("standup", "Standup",
            ("Yesterday", "per person, what they finished since the last standup, as \"Name: …\""),
            ("Today", "per person, what they work on next, as \"Name: …\""),
            ("Blockers", "per person, what blocks them and who can help, as \"Name: …\"")),
        Type("interview", "Interview",
            ("Strengths", "the candidate's strengths, each with what showed it"),
            ("Concerns", "gaps or risks, each with what raised it"),
            ("Follow-up questions", "what to ask or check in a next round")),
        Type("customer-call", "Customer call",
            ("Needs", "what the customer is trying to do"),
            ("Pain points", "problems they have today"),
            ("Objections", "doubts about price, product or timing")),
        Type("planning", "Planning",
            ("Goals", "what the plan is meant to achieve"),
            ("Scope", "what is in, and what was left out"),
            ("Risks", "risks and dependencies named")),
        Type("retro", "Retro",
            ("Went well", "what worked, to keep doing"),
            ("To improve", "what went badly or slowly"),
            ("Ideas", "changes suggested to try next time")),
    ];

    /// <summary>
    /// Headings the app writes in a note itself, which a type's name can't take: in a note, a type's sections sit
    /// under a heading of its name.
    /// </summary>
    public static readonly IReadOnlySet<string> Reserved = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "Summary", "Decisions", "Action items", "Open questions", "Since last time", "Changes earlier decisions", "My notes", "Transcript",
    };

    /// <summary>The type with this key, built-in or yours; null when there is none (a type you deleted).</summary>
    public static MeetingType? Find(string? key, IReadOnlyList<MeetingType> custom) =>
        key is null ? null
        : BuiltIn.FirstOrDefault(t => string.Equals(t.Key, key, StringComparison.Ordinal))
            ?? custom.FirstOrDefault(t => string.Equals(t.Key, key, StringComparison.Ordinal));

    /// <summary>The type a summary is made with: the meeting's own, else its project's, else General.</summary>
    public static MeetingType Of(string? meeting, string? project, IReadOnlyList<MeetingType> custom) =>
        Find(meeting, custom) ?? Find(project, custom) ?? General;

    /// <summary>The type with this name, built-in or yours (a note names its type); null when there is none.</summary>
    public static MeetingType? Named(string? name, IReadOnlyList<MeetingType> custom) =>
        name is null ? null
        : BuiltIn.FirstOrDefault(t => string.Equals(t.Name, name.Trim(), StringComparison.OrdinalIgnoreCase))
            ?? custom.FirstOrDefault(t => string.Equals(t.Name, name.Trim(), StringComparison.OrdinalIgnoreCase));

    private static MeetingType Type(string key, string name, params (string Name, string Instruction)[] sections) =>
        new() { Key = key, Name = name, Sections = [.. sections.Select(s => new TypeSection { Name = s.Name, Instruction = s.Instruction })] };
}
