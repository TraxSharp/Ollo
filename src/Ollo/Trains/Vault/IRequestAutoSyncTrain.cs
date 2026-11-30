using Ollo.Trains.Commands;
using Trax.Effect.Services.ServiceTrain;

namespace Ollo.Trains.Vault;

public interface IRequestAutoSyncTrain : IServiceTrain<RequestAutoSyncInput, MeetingAnswer>;
