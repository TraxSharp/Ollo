using System.Text.Json.Nodes;
using Ollo.Audio;
using Ollo.Machines;
using Trax.StateMachine.Persistence;

namespace Ollo.Trains.Commands;

/// <summary>
/// Hashes the intake file named by the hash and fires <c>Arrived</c> only when the two agree; or, without the speech
/// tools, <c>WaitForTools</c>, so a transcription that could only fail waits for them instead.
/// </summary>
internal static class Arrivals
{
    public static async Task<MeetingAnswer> Check(
        IMachineInstances instances,
        MeetingPaths paths,
        AudioHasher hasher,
        SpeechTools tools,
        string sha256,
        CancellationToken ct
    )
    {
        if (!MeetingPaths.IsSha256(sha256))
            return MeetingAnswer.Refused("BAD_HASH");
        var actual = await hasher.HashIfPresent(paths.Intake(sha256), ct).ConfigureAwait(false);
        if (actual is null)
            return MeetingAnswer.Refused("NOT_IN_INTAKE");
        if (!string.Equals(actual, sha256, StringComparison.Ordinal))
            return MeetingAnswer.Refused("HASH_MISMATCH");

        return tools.Ready
            ? await Advance
                .Meeting(instances, sha256, MeetingTrigger.Arrived, new JsonObject { ["sha256"] = actual }, ct)
                .ConfigureAwait(false)
            : await Advance.Meeting(instances, sha256, MeetingTrigger.WaitForTools, input: null, ct).ConfigureAwait(false);
    }
}
