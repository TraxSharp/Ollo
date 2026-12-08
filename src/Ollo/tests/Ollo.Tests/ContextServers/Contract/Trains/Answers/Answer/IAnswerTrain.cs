namespace Ollo.Tests.ContextServers.Contract.Answers.Answer;

/// <summary>Answers Mutation.answer. Answer an item's question. Feature `questions`.</summary>
public interface IAnswerTrain
    : global::Trax.Effect.Services.ServiceTrain.IServiceTrain<global::Ollo.Tests.ContextServers.Contract.Models.AnswerInput, global::Ollo.Tests.ContextServers.Contract.Models.AnswerResult>;
