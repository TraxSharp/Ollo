using Trax.Effect.Services.ServiceTrain;

namespace Ollo.Trains.Corrections;

public interface ICorrectionsTrain : IServiceTrain<CorrectionsInput, CorrectionsView>;
