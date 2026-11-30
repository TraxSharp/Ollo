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

/// <summary>The page's filing form, applied by <see cref="Edits"/>.</summary>
public class FireEdit(IMachineInstances instances, MeetingCatalog catalog)
    : EffectJunction<EditMeetingInput, MeetingAnswer>
{
    public override Task<MeetingAnswer> Run(EditMeetingInput input) =>
        Edits.Apply(instances, catalog, input, CancellationToken);
}
