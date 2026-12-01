using Ollo.Audio;
using Ollo.Auth;
using Ollo.Catalog;
using Ollo.Machines;
using Ollo.Trains.Commands;
using Trax.Core.Functional;
using Trax.Effect.Attributes;
using Trax.Effect.Services.EffectJunction;
using Trax.Effect.Services.ServiceTrain;
using Trax.StateMachine.Persistence;

namespace Ollo.Trains.Library;

/// <summary>
/// Filing a meeting, from the page (<c>editMeeting</c>) or from its note in Obsidian (<c>noteEdited</c>): checks what
/// the entry machine cannot (the meeting and the project exist, and the project is active unless the meeting is in it
/// already), tidies the form, makes sure the meeting has an entry, then fires Edit. Problems: <c>BAD_HASH</c>, <c>NO_MEETING</c>, <c>BAD_TITLE</c>,
/// <c>BAD_TAG</c>, <c>TOO_MANY_TAGS</c>, <c>BAD_NOTES</c>, <c>NO_PROJECT</c>, <c>PROJECT_ARCHIVED</c>.
/// </summary>
internal static class Edits
{
    public static async Task<MeetingAnswer> Apply(IMachineInstances instances, MeetingCatalog catalog, EditMeetingInput input, CancellationToken ct)
    {
        if (!MeetingPaths.IsSha256(input.Sha256))
            return MeetingAnswer.Refused("BAD_HASH");
        if (await catalog.StateOfMeeting(input.Sha256, ct).ConfigureAwait(false) is null)
            return MeetingAnswer.Refused("NO_MEETING");

        var title = Tidy(input.Title);
        if (title is { Length: > EntryLimits.Title } || (title?.Any(char.IsControl) ?? false))
            return MeetingAnswer.Refused("BAD_TITLE");

        var tags = (input.Tags ?? [])
            .Select(t => t.Trim())
            .Where(t => t.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
        if (tags.Length > EntryLimits.Tags)
            return MeetingAnswer.Refused("TOO_MANY_TAGS");
        if (tags.Any(t => t.Length > EntryLimits.Tag || t.Any(char.IsControl)))
            return MeetingAnswer.Refused("BAD_TAG");

        var notes = string.IsNullOrWhiteSpace(input.Notes) ? null : input.Notes;
        if (notes is { Length: > EntryLimits.Notes })
            return MeetingAnswer.Refused("BAD_NOTES");

        var project = Tidy(input.ProjectKey);
        // An archived project keeps the meetings it has: only filing another meeting into it is refused.
        var filedThere = project is not null
            && string.Equals((await catalog.EntryOfMeeting(input.Sha256, ct).ConfigureAwait(false))?.ProjectKey, project, StringComparison.Ordinal);
        if (project is not null && !filedThere)
        {
            var state = await catalog.StateOfProject(project, ct).ConfigureAwait(false);
            if (state is null)
                return MeetingAnswer.Refused("NO_PROJECT");
            if (string.Equals(state, nameof(ProjectState.Archived), StringComparison.Ordinal))
                return MeetingAnswer.Refused("PROJECT_ARCHIVED");
        }

        await Entries.Ensure(instances, input.Sha256, ct).ConfigureAwait(false);
        return await Advance
            .Fire<EntryMachine>(
                instances,
                EntryMachine.KeyFor(input.Sha256),
                nameof(EntryTrigger.Edit),
                Advance.Input(
                    new EditEntryInput
                    {
                        Title = title,
                        RecordedAt = input.RecordedAt?.ToUniversalTime().ToString("O", System.Globalization.CultureInfo.InvariantCulture),
                        ProjectKey = project,
                        Tags = tags,
                        Notes = notes,
                    }
                ),
                ct
            )
            .ConfigureAwait(false);
    }

    public static string? Tidy(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
}
