namespace Ollo.Tests.ContextServers.Contract.Files.File;

/// <summary>Answers Mutation.file. File a meeting's action or decision. Feature `filing`.</summary>
public interface IFileTrain
    : global::Trax.Effect.Services.ServiceTrain.IServiceTrain<global::Ollo.Tests.ContextServers.Contract.Models.FileInput, global::Ollo.Tests.ContextServers.Contract.Models.FileResult>;
