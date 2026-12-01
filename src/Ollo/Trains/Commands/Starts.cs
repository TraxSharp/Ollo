using Ollo.Audio;
using Ollo.Machines;
using Trax.StateMachine.Persistence;

namespace Ollo.Trains.Commands;

/// <summary>
/// Starts a meeting keyed by its hash, and its entry. Shared by the sync job's announce and the page's recorder.
/// Problems: <c>BAD_HASH</c>, <c>BAD_NAME</c>, <c>BAD_SIZE</c>, <c>TOO_BIG</c> (over <see cref="Intake.RecordingUpload.MaxBytes"/>),
/// <c>DUPLICATE</c>.
/// </summary>
internal static class Starts
{
    public static async Task<MeetingAnswer> Meeting(
        IMachineInstances instances,
        string fileName,
        long sizeBytes,
        string sha256,
        DateTimeOffset? recordedAt,
        bool youOnLeft,
        CancellationToken ct
    )
    {
        if (!MeetingPaths.IsSha256(sha256))
            return MeetingAnswer.Refused("BAD_HASH");
        var name = fileName.Trim();
        if (name.Length is 0 or > 255 || name.Any(char.IsControl))
            return MeetingAnswer.Refused("BAD_NAME");
        if (sizeBytes <= 0)
            return MeetingAnswer.Refused("BAD_SIZE");
        // A recording the upload would refuse is refused here, so it is never left Announced.
        if (sizeBytes > Intake.RecordingUpload.MaxBytes)
            return MeetingAnswer.Refused("TOO_BIG");

        var instance = await instances
            .Start<MeetingMachine>(
                MeetingMachine.KeyFor(sha256),
                MeetingMachine.ContextFor(name, sizeBytes, sha256, youOnLeft),
                ct
            )
            .ConfigureAwait(false);
        // The entry the user files it under. Started on every announce: a no-op when it exists.
        await Library
            .Entries.Ensure(
                instances,
                sha256,
                ct,
                recordedAt?.ToUniversalTime().ToString("O", System.Globalization.CultureInfo.InvariantCulture)
            )
            .ConfigureAwait(false);
        return instance.Created
            ? new MeetingAnswer { State = instance.State }
            : MeetingAnswer.Refused("DUPLICATE", instance.State);
    }
}
