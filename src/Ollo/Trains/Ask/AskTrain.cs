using Ollo.Auth;
using Trax.Core.Functional;
using Trax.Effect.Attributes;
using Trax.Effect.Services.ServiceTrain;

namespace Ollo.Trains.Ask;

/// <summary>Answers a question from your meetings: the most relevant ones go to your model server, which cites them.</summary>
[TraxAuthorize(Roles = OlloRoles.User)]
[TraxQuery(Namespace = "meetings", Description = "Answers a question from your meetings, citing them")]
public class AskTrain : ServiceTrain<AskInput, AskView>, IAskTrain
{
    protected override Task<Either<Exception, AskView>> Junctions() => Chain<AnswerQuestion>().Resolve();
}
