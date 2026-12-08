using Trax.Core.Junction;
using Models = Ollo.Tests.ContextServers.Contract.Models;

namespace Ollo.Tests.ContextServers.Contract.Files.File.Junctions;

public sealed class FileJunction(FakeServer server) : Junction<Models.FileInput, Models.FileResult>
{
    public override Task<Models.FileResult> Run(Models.FileInput input) => Task.FromResult<Models.FileResult>(ContractAnswers.File(server));
}
