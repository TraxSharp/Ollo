using Ollo.Auth;
using Ollo.Trains.Commands;
using Ollo.Trains.Notes.Junctions;
using Trax.Core.Functional;
using Trax.Effect.Attributes;
using Trax.Effect.Services.ServiceTrain;

namespace Ollo.Trains.Notes;

/// <summary>The sync job copied an offered note into the vault, checked against its hash.</summary>
[TraxAuthorize(Roles = OlloRoles.Sync)]
[TraxMutation(GraphQLOperation.Run, Description = "Says the Mac copied a meeting's note into the vault")]
public class NoteFetchedTrain : ServiceTrain<NoteFetchedInput, MeetingAnswer>, INoteFetchedTrain
{
    protected override Task<Either<Exception, MeetingAnswer>> Junctions() => Chain<FireFetched>().Resolve();
}
