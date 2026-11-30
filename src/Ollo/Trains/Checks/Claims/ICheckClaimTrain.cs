using Trax.Effect.Services.ServiceTrain;

namespace Ollo.Trains.Checks.Claims;

public interface ICheckClaimTrain : IServiceTrain<Claim, ClaimVerdict>;
