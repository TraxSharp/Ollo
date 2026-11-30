using Ollo.Audio;
using Ollo.Catalog;
using Ollo.Trains.Commands;
using Trax.Effect.Services.EffectJunction;
using Trax.StateMachine.Persistence;

namespace Ollo.Trains.Vault.Junctions;

public class FireAutoRequest(IMachineInstances instances, MeetingCatalog catalog, MeetingPaths paths, TimeProvider clock)
    : EffectJunction<RequestAutoSyncInput, MeetingAnswer>
{
    public override Task<MeetingAnswer> Run(RequestAutoSyncInput input) =>
        string.Equals(input.Vault ?? "notes", "notes", StringComparison.Ordinal)
            ? Requests.Fire(instances, catalog, paths, clock, auto: true, CancellationToken)
            : Task.FromResult(MeetingAnswer.Refused("NO_VAULT"));
}
