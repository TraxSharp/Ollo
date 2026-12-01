using Ollo.Audio;
using Ollo.Auth;
using Ollo.Catalog;
using Ollo.Machines;
using Ollo.Trains.Commands;
using Trax.Core.Functional;
using Trax.Effect.Attributes;
using Trax.Effect.Services.EffectJunction;
using Trax.Effect.Services.ServiceTrain;
using Trax.StateMachine;
using Trax.StateMachine.Persistence;

namespace Ollo.Trains.Library;

internal static class Entries
{
    private const int ConflictAttempts = 10;

    /// <summary>Starts the meeting's entry if it has none: meetings announced before entries existed have none.</summary>
    public static Task<MachineInstance> Ensure(
        IMachineInstances instances,
        string sha256,
        CancellationToken ct,
        string? recordedAt = null
    ) =>
        instances.Start<EntryMachine>(
            EntryMachine.KeyFor(sha256),
            EntryMachine.ContextFor(sha256, recordedAt),
            ct
        );

    /// <summary>
    /// Fires one of the entry's list changes (<see cref="EntryDeltas"/>), which apply to the entry as it is when they
    /// land. Two at once can still meet in the database, where the later write is refused as <c>CONFLICT</c>: that
    /// one is fired again at once, against the entry the first one left.
    /// </summary>
    public static async Task<MeetingAnswer> Change<T>(
        IMachineInstances instances,
        string sha256,
        EntryTrigger trigger,
        T input,
        CancellationToken ct
    )
    {
        var conflict = RefusalCode.Conflict.ToWire();
        var json = Advance.Input(input);
        for (var attempt = 1; ; attempt++)
        {
            var answer = await Advance
                .Fire<EntryMachine>(instances, EntryMachine.KeyFor(sha256), trigger.ToString(), json?.DeepClone(), ct)
                .ConfigureAwait(false);
            if (!string.Equals(answer.Problem, conflict, StringComparison.Ordinal) || attempt == ConflictAttempts)
                return answer;
        }
    }
}
