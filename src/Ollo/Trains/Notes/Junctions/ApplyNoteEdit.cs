using Ollo.Audio;
using Ollo.Catalog;
using Ollo.Machines;
using Ollo.Obsidian;
using Ollo.Trains.Commands;
using Ollo.Trains.Library;
using Microsoft.Extensions.Options;
using Trax.Effect.Services.EffectJunction;
using Trax.StateMachine.Persistence;

namespace Ollo.Trains.Notes.Junctions;

/// <summary>
/// Checks the copied note's hash, reads it, finds (or starts) the project it names, files the meeting, and sets the
/// ticked action items. Problems as for <c>editMeeting</c>, plus <c>NOT_IN_NOTES_IN</c> and <c>HASH_MISMATCH</c>.
/// </summary>
public class ApplyNoteEdit(IMachineInstances instances, MeetingCatalog catalog, MeetingPaths paths, AudioHasher hasher, IOptions<OlloOptions> options)
    : EffectJunction<NoteEditedInput, MeetingAnswer>
{
    public override async Task<MeetingAnswer> Run(NoteEditedInput input)
    {
        if (!MeetingPaths.IsSha256(input.Sha256) || !MeetingPaths.IsSha256(input.Hash))
            return MeetingAnswer.Refused("BAD_HASH");
        var path = paths.NoteEdit(input.Sha256);
        var actual = await hasher.HashIfPresent(path, CancellationToken).ConfigureAwait(false);
        if (actual is null)
            return MeetingAnswer.Refused("NOT_IN_NOTES_IN");
        if (!string.Equals(actual, input.Hash, StringComparison.Ordinal))
            return MeetingAnswer.Refused("HASH_MISMATCH");

        var edit = NoteReader.Read(await File.ReadAllTextAsync(path, CancellationToken).ConfigureAwait(false), Zones.Of(options.Value));
        File.Delete(path);
        var view = await catalog.Timeline(CancellationToken).ConfigureAwait(false);
        var meeting = view.Meetings.FirstOrDefault(m => string.Equals(m.Sha256, input.Sha256, StringComparison.Ordinal));
        if (meeting is null)
            return MeetingAnswer.Refused("NO_MEETING");

        var project = await Project(edit.ProjectName, view).ConfigureAwait(false);
        var filed = await Edits
            .Apply(
                instances,
                catalog,
                new EditMeetingInput
                {
                    Sha256 = input.Sha256,
                    Title = edit.Title,
                    RecordedAt = edit.RecordedAt ?? meeting.RecordedAt,
                    ProjectKey = project,
                    Tags = edit.Tags,
                    Notes = edit.MyNotes,
                },
                CancellationToken
            )
            .ConfigureAwait(false);
        if (filed.Problem is not null)
            return filed;
        return await Advance
            .Fire<EntryMachine>(
                instances,
                EntryMachine.KeyFor(input.Sha256),
                nameof(EntryTrigger.SetDone),
                Advance.Input(new SetDoneInput { Done = [.. edit.Done.Take(EntryLimits.Done)] }),
                CancellationToken
            )
            .ConfigureAwait(false);
    }

    /// <summary>The project named in the note: an existing one by name (any case), or a new one.</summary>
    private async Task<string?> Project(string? name, TimelineView view)
    {
        var tidy = name is null ? null : ProjectNames.Tidy(name);
        if (tidy is null)
            return null;
        var existing = view.Projects.FirstOrDefault(p => string.Equals(p.Name, tidy, StringComparison.OrdinalIgnoreCase));
        if (existing is not null)
            return existing.Key;
        var key = Guid.NewGuid().ToString("N", System.Globalization.CultureInfo.InvariantCulture);
        await instances
            .Start<ProjectMachine>(ProjectMachine.KeyFor(key), ProjectMachine.ContextFor(key, tidy), CancellationToken)
            .ConfigureAwait(false);
        return key;
    }
}
