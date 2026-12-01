using Ollo.Catalog;
using Ollo.Machines;
using Ollo.Obsidian;
using Ollo.Trains.Library;
using Trax.StateMachine.Persistence;

namespace Ollo.Trains.Notes.Junctions;

/// <summary>
/// How a note brought back from the vault is filed: as far as the library allows, never refused. The note was
/// written elsewhere (another copy of Ollo, a teammate, Obsidian), so it may hold what <c>editMeeting</c> would
/// refuse. The title and your notes are cut to their limits, a tag that isn't one is dropped and the rest kept up to
/// the limit, and a project archived here is left off.
/// </summary>
internal static class ImportFiling
{
    public static async Task<EditMeetingInput> Of(IMachineInstances instances, string sha, NoteEdit edit, TimelineView view, CancellationToken ct) =>
        new()
        {
            Sha256 = sha,
            Title = Cut(Edits.Tidy(Plain(edit.Title)), EntryLimits.Title),
            RecordedAt = edit.RecordedAt,
            ProjectKey = await Project(instances, edit.ProjectName, view, ct).ConfigureAwait(false),
            Tags = edit.Tags
                .Select(t => t.Trim())
                .Where(t => t.Length is > 0 and <= EntryLimits.Tag && !t.Any(char.IsControl))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Take(EntryLimits.Tags)
                .ToList(),
            Notes = Cut(edit.MyNotes, EntryLimits.Notes),
        };

    private static async Task<string?> Project(IMachineInstances instances, string? name, TimelineView view, CancellationToken ct)
    {
        var tidy = name is null ? null : ProjectNames.Tidy(name);
        var named = view.Projects.Where(p => string.Equals(p.Name, tidy, StringComparison.OrdinalIgnoreCase)).ToList();
        if (named.Count > 0)
            return named.FirstOrDefault(p => !p.Archived)?.Key;
        return await NoteProjects.Find(instances, name, view, ct).ConfigureAwait(false);
    }

    /// <summary>A title is one line: control characters become spaces.</summary>
    private static string? Plain(string? s) => s is null ? null : new string(s.Select(c => char.IsControl(c) ? ' ' : c).ToArray());

    /// <summary>At most <paramref name="most"/> characters, not splitting a character that takes two.</summary>
    internal static string? Cut(string? s, int most)
    {
        if (s is null || s.Length <= most)
            return s;
        var end = char.IsHighSurrogate(s[most - 1]) ? most - 1 : most;
        return s[..end].TrimEnd();
    }
}
