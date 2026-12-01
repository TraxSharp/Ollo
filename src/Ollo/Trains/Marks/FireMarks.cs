using Ollo.Audio;
using Ollo.Catalog;
using Ollo.Machines;
using Ollo.Trains.Commands;
using Ollo.Trains.Library;
using Trax.Effect.Services.EffectJunction;
using Trax.StateMachine.Persistence;

namespace Ollo.Trains.Marks;

/// <summary>
/// Tidies the notes (trimmed, empty ones dropped, times rounded to a tenth of a second, in time order), merges them
/// with the ones there when asked, and fires SetMarks. Problems: <c>BAD_HASH</c>, <c>NO_MEETING</c>, <c>BAD_MARK</c>
/// (also a new or changed note past <see cref="MarkBound"/>), <c>TOO_MANY_MARKS</c>. A note already stored past it
/// (saved before the bound, say) is kept as it is: the page sends every note back with each save.
/// </summary>
public class FireMarks(IMachineInstances instances, MeetingCatalog catalog) : EffectJunction<SaveMarksCommand, MeetingAnswer>
{
    public override async Task<MeetingAnswer> Run(SaveMarksCommand input)
    {
        if (!MeetingPaths.IsSha256(input.Sha256))
            return MeetingAnswer.Refused("BAD_HASH");
        var given = input.Marks.Select(m => Tidy(m.At, m.Text)).Where(m => m.Text.Length > 0).ToList();
        if (given.Exists(m => !double.IsFinite(m.At) || m.At < 0 || m.Text.Length > EntryLimits.Mark || m.Text.Any(c => char.IsControl(c) && c != '\n')))
            return MeetingAnswer.Refused("BAD_MARK");
        if (await catalog.FileOfMeeting(input.Sha256, CancellationToken).ConfigureAwait(false) is not { } meeting)
            return MeetingAnswer.Refused("NO_MEETING");
        var stored = (await catalog.EntryOfMeeting(input.Sha256, CancellationToken).ConfigureAwait(false))?.Marks ?? [];
        var latest = MarkBound.Latest(meeting.AudioSeconds);
        var unchanged = stored.Select(m => Tidy(m.At, m.Text)).ToHashSet();
        if (given.Exists(m => m.At > latest && !unchanged.Contains(m)))
            return MeetingAnswer.Refused("BAD_MARK");

        await Entries.Ensure(instances, input.Sha256, CancellationToken).ConfigureAwait(false);
        var kept = input.Merge == true ? stored : [];
        var marks = kept.Concat(given).Distinct().OrderBy(m => m.At).ToArray();
        if (marks.Length > EntryLimits.Marks)
            return MeetingAnswer.Refused("TOO_MANY_MARKS");
        if (input.Merge == true)
            return await Entries
                .Change(instances, input.Sha256, EntryTrigger.AddMarks, new AddMarksInput { Marks = [.. given] }, CancellationToken)
                .ConfigureAwait(false);
        return await Advance
            .Fire<EntryMachine>(
                instances,
                EntryMachine.KeyFor(input.Sha256),
                nameof(EntryTrigger.SetMarks),
                Advance.Input(new SetMarksInput { Marks = marks }),
                CancellationToken
            )
            .ConfigureAwait(false);
    }

    private static Mark Tidy(double at, string text) =>
        new() { At = Math.Round(at, 1, MidpointRounding.AwayFromZero), Text = text.Trim().Replace("\r\n", "\n", StringComparison.Ordinal) };
}
