using Trax.Effect.Services.ServiceTrain;

namespace Ollo.Trains.Checks.FollowUp;

public interface IFollowUpItemTrain : IServiceTrain<OpenItem, ItemFollowUp>;
