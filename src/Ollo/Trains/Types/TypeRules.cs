using System.Globalization;
using Ollo.Machines;
using Ollo.Summaries;

namespace Ollo.Trains.Types;

/// <summary>
/// Tidies one of your meeting types as you send it, or says what's wrong with it: <c>BAD_TYPE_NAME</c> (empty, too
/// long, a heading the note uses itself, a built-in type's name, or one of yours twice), <c>NO_SECTIONS</c>,
/// <c>TOO_MANY_SECTIONS</c>, <c>BAD_SECTION</c> (empty, too long, or twice in one type).
/// </summary>
internal static class TypeRules
{
    public static (MeetingType? Type, string? Problem) Tidy(MeetingTypeInput input, ISet<string> names)
    {
        var name = input.Name.Trim();
        if (name.Length is 0 or > MeetingTypesMachine.LongestName || Bad(name) || MeetingTypes.Reserved.Contains(name)
            || MeetingTypes.Named(name, []) is not null || !names.Add(name))
            return (null, "BAD_TYPE_NAME");
        var sections = input.Sections
            .Select(s => new TypeSection { Name = s.Name.Trim(), Instruction = (s.Instruction ?? "").Trim() })
            .Where(s => s.Name.Length > 0 || s.Instruction.Length > 0)
            .ToArray();
        if (sections.Length == 0)
            return (null, "NO_SECTIONS");
        if (sections.Length > MeetingTypesMachine.MostSections)
            return (null, "TOO_MANY_SECTIONS");
        if (sections.Any(s => s.Name.Length is 0 or > MeetingTypesMachine.LongestName || Bad(s.Name)
                || s.Instruction.Length > MeetingTypesMachine.LongestInstruction || s.Instruction.Any(char.IsControl))
            || sections.DistinctBy(s => s.Name, StringComparer.OrdinalIgnoreCase).Take(sections.Length + 1).Count() != sections.Length)
            return (null, "BAD_SECTION");
        return (new MeetingType { Key = input.Key ?? "", Name = name, Sections = sections }, null);
    }

    /// <summary>
    /// A key for a new type, from its name ("my-" and the name in lowercase words), made unique among
    /// <paramref name="taken"/>.
    /// </summary>
    public static string NewKey(string name, ISet<string> taken)
    {
        var stem = "my-" + (Stored.Tag(name) ?? "type");
        var key = stem;
        for (var n = 2; !taken.Add(key); n++)
            key = string.Create(CultureInfo.InvariantCulture, $"{stem}-{n}");
        return key;
    }

    /// <summary>A control character, or one that would make a heading something else in Markdown.</summary>
    private static bool Bad(string s) => s.Any(char.IsControl) || s.StartsWith('#') || s.StartsWith('-');
}
