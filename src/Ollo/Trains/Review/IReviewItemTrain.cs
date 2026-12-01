using Ollo.Trains.Commands;
using Trax.Effect.Services.ServiceTrain;

namespace Ollo.Trains.Review;

public interface IReviewItemTrain : IServiceTrain<ReviewItemInput, MeetingAnswer>;
