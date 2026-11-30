using System.Globalization;
using Ollo.Audio;
using Ollo.Catalog;
using Ollo.Machines;
using Ollo.Trains.Commands;
using Trax.Effect.Services.EffectJunction;
using Trax.StateMachine.Persistence;

namespace Ollo.Trains.Vault.Junctions;

public class FireRequest(IMachineInstances instances, MeetingCatalog catalog, MeetingPaths paths, TimeProvider clock)
    : EffectJunction<RequestSyncInput, MeetingAnswer>
{
    public override Task<MeetingAnswer> Run(RequestSyncInput input) =>
        string.Equals(input.Vault ?? "notes", "notes", StringComparison.Ordinal)
            ? Requests.Fire(instances, catalog, paths, clock, auto: false, CancellationToken)
            : Task.FromResult(MeetingAnswer.Refused("NO_VAULT"));
}
