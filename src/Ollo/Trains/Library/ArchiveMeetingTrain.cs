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

/// <summary>Archives or restores a meeting's entry. The meeting and its transcript are untouched.</summary>
[TraxAuthorize(Roles = OlloRoles.User)]
[TraxMutation(GraphQLOperation.Run, Description = "Archives or restores a meeting on the timeline")]
public class ArchiveMeetingTrain : ServiceTrain<ArchiveMeetingInput, MeetingAnswer>, IArchiveMeetingTrain
{
    protected override Task<Either<Exception, MeetingAnswer>> Junctions() => Chain<FireArchive>().Resolve();
}
