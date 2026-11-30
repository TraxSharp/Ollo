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

internal static class Entries
{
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
}
