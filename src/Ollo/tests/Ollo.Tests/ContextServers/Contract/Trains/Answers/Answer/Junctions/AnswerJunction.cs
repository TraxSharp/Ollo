using Trax.Core.Junction;
using Models = Ollo.Tests.ContextServers.Contract.Models;

namespace Ollo.Tests.ContextServers.Contract.Answers.Answer.Junctions;

public sealed class AnswerJunction(FakeServer server) : Junction<Models.AnswerInput, Models.AnswerResult>
{
    public override Task<Models.AnswerResult> Run(Models.AnswerInput input) => Task.FromResult<Models.AnswerResult>(ContractAnswers.Answer(server));
}
