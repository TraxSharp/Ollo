using Ollo.Auth;
using Ollo.Trains.Commands;
using Trax.Core.Functional;
using Trax.Effect.Attributes;
using Trax.Effect.Services.ServiceTrain;

namespace Ollo.Trains.Types;

/// <summary>Sets your own meeting types; the next summary of a meeting of one of them uses its sections.</summary>
[TraxAuthorize(Roles = OlloRoles.User)]
[TraxMutation(GraphQLOperation.Run, Description = "Sets your own meeting types")]
public class SaveMeetingTypesTrain : ServiceTrain<SaveMeetingTypesCommand, MeetingAnswer>, ISaveMeetingTypesTrain
{
    protected override Task<Either<Exception, MeetingAnswer>> Junctions() => Chain<FireMeetingTypes>().Resolve();
}
