using Ollo.Audio;
using Ollo.Catalog;
using Ollo.Machines;
using Ollo.Trains.Commands;
using Ollo.Trains.Library;
using Trax.Effect.Services.EffectJunction;
using Trax.StateMachine.Persistence;

namespace Ollo.Trains.Speakers;

/// <summary>
/// Tidies the names (trimmed; a blank name or one equal to its label dropped) and fires NameSpeakers. Problems:
/// <c>BAD_HASH</c>, <c>NO_MEETING</c>, <c>BAD_SPEAKER</c>, <c>TOO_MANY_SPEAKERS</c>.
/// </summary>
public class FireNameSpeakers(IMachineInstances instances, MeetingCatalog catalog)
    : EffectJunction<NameSpeakersCommand, MeetingAnswer>
{
    public override async Task<MeetingAnswer> Run(NameSpeakersCommand input)
    {
        if (!MeetingPaths.IsSha256(input.Sha256))
            return MeetingAnswer.Refused("BAD_HASH");
        var names = input.Names
            .Select(n => new SpeakerName { Label = n.Label.Trim(), Name = n.Name.Trim() })
            .Where(n => n.Name.Length > 0 && !string.Equals(n.Name, n.Label, StringComparison.Ordinal))
            .DistinctBy(n => n.Label, StringComparer.Ordinal)
            .ToArray();
        if (names.Length > EntryLimits.Speakers)
            return MeetingAnswer.Refused("TOO_MANY_SPEAKERS");
        if (names.Any(n => Bad(n.Label) || Bad(n.Name)))
            return MeetingAnswer.Refused("BAD_SPEAKER");
        if (await catalog.StateOfMeeting(input.Sha256, CancellationToken).ConfigureAwait(false) is null)
            return MeetingAnswer.Refused("NO_MEETING");

        await Entries.Ensure(instances, input.Sha256, CancellationToken).ConfigureAwait(false);
        return await Advance
            .Fire<EntryMachine>(
                instances,
                EntryMachine.KeyFor(input.Sha256),
                nameof(EntryTrigger.NameSpeakers),
                Advance.Input(new NameSpeakersInput { Names = names }),
                CancellationToken
            )
            .ConfigureAwait(false);
    }

    private static bool Bad(string s) =>
        s.Length is 0 or > EntryLimits.SpeakerName || s.Any(c => char.IsControl(c) || c is '*' or '[' or ']');
}
