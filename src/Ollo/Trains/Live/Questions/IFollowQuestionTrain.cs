using Trax.Effect.Services.ServiceTrain;

namespace Ollo.Trains.Live.Questions;

public interface IFollowQuestionTrain : IServiceTrain<OpenQuestion, QuestionFollowUp>;
