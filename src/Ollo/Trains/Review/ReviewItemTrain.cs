using Ollo.Auth;
using Ollo.Trains.Commands;
using Trax.Core.Functional;
using Trax.Effect.Attributes;
using Trax.Effect.Services.ServiceTrain;

namespace Ollo.Trains.Review;

/// <summary>
/// Keeps or dismisses one of a meeting's questions, decisions or action items, after the meeting. A dismissed one
/// leaves the notes, the Obsidian note, the brief and the follow-ups; the summary itself is not changed.
/// </summary>
[TraxAuthorize(Roles = OlloRoles.User)]
[TraxMutation(GraphQLOperation.Run, Description = "Keeps or dismisses one of a meeting's questions, decisions or action items")]
public class ReviewItemTrain : ServiceTrain<ReviewItemInput, MeetingAnswer>, IReviewItemTrain
{
    protected override Task<Either<Exception, MeetingAnswer>> Junctions() => Chain<FireReview>().Resolve();
}
