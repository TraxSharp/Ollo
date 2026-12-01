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
/// (also a time past the end of the recording, or past a day while its length isn't known), <c>TOO_MANY_MARKS</c>.
/// </summary>
public class FireMarks(IMachineInstances instances, MeetingCatalog catalog) : EffectJunction<SaveMarksCommand, MeetingAnswer>
{
    /// <summary>The latest a note may be while the recording's length isn't known yet (it is still being made).</summary>
    private const double MostSeconds = 24 * 60 * 60;

    /// <summary>A note may sit a little past the end: an imported meeting's length is rounded to the minute.</summary>
    private const double PastTheEnd = 60;

    public override async Task<MeetingAnswer> Run(SaveMarksCommand input)
    {
        if (!MeetingPaths.IsSha256(input.Sha256))
            return MeetingAnswer.Refused("BAD_HASH");
        var given = input.Marks
            .Select(m => new Mark { At = Math.Round(m.At, 1, MidpointRounding.AwayFromZero), Text = m.Text.Trim().Replace("\r\n", "\n", StringComparison.Ordinal) })
            .Where(m => m.Text.Length > 0)
            .ToList();
        if (given.Exists(m => !double.IsFinite(m.At) || m.At < 0 || m.Text.Length > EntryLimits.Mark || m.Text.Any(c => char.IsControl(c) && c != '\n')))
            return MeetingAnswer.Refused("BAD_MARK");
        if (await catalog.FileOfMeeting(input.Sha256, CancellationToken).ConfigureAwait(false) is not { } meeting)
            return MeetingAnswer.Refused("NO_MEETING");
        var latest = meeting.AudioSeconds is { } seconds ? seconds + PastTheEnd : MostSeconds;
        if (given.Exists(m => m.At > latest))
            return MeetingAnswer.Refused("BAD_MARK");

        await Entries.Ensure(instances, input.Sha256, CancellationToken).ConfigureAwait(false);
        var kept = input.Merge == true ? (await catalog.EntryOfMeeting(input.Sha256, CancellationToken).ConfigureAwait(false))?.Marks ?? [] : [];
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
}
