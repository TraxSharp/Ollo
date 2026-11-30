using Trax.Effect.Services.ServiceTrain;

namespace Ollo.Trains.Checks.Reversal;

public interface ICompareDecisionsTrain : IServiceTrain<DecisionPair, ReversalVerdict>;
