using Ollo.Tests.ContextServers.Contract.Files.File.Junctions;

namespace Ollo.Tests.ContextServers.Contract.Files.File;

/// <summary>Answers Mutation.file. File a meeting's action or decision. Feature `filing`.</summary>
// [TraxAuthorize] admits any signed-in caller. Decide who may call this field: narrow it with Roles
// or Policy. The field is idempotent: its answers are kept per caller, so it stays signed-in only.
[global::Trax.Effect.Attributes.TraxAuthorize]
public class FileTrain
    : global::Trax.Effect.Services.ServiceTrain.ServiceTrain<global::Ollo.Tests.ContextServers.Contract.Models.FileInput, global::Ollo.Tests.ContextServers.Contract.Models.FileResult>,
        IFileTrain
{
    protected override global::System.Threading.Tasks.Task<
        global::Trax.Core.Functional.Either<global::System.Exception, global::Ollo.Tests.ContextServers.Contract.Models.FileResult>
    > Junctions() => Chain<FileJunction>().Resolve();
}
