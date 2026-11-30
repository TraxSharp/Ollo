using Trax.Effect.Services.ServiceTrain;

namespace Ollo.Trains.Transcribe;

public interface ITranscribeTrain : IServiceTrain<TranscribeInput, TranscribeOutput>;
