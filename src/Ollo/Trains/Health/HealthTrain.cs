using Ollo.Trains.Health.Junctions;
using Trax.Core.Functional;
using Trax.Effect.Services.ServiceTrain;

namespace Ollo.Trains.Health;

/// <summary>
/// Every 30 s (scheduled in Program.cs): moves the ModelLink to what the model server says, then, while the model is free,
/// starts the summary of the meeting that has waited longest in <c>Transcribed</c> (then, once each, those summarized
/// before auto-tagging); one at a time. Then adds each summary's new topic tags to its meeting. Not on the schema.
/// </summary>
public class HealthTrain : ServiceTrain<HealthInput, HealthOutput>, IHealthTrain
{
    protected override Task<Either<Exception, HealthOutput>> Junctions() =>
        Chain<CheckModel>().Chain<StartSummaries>().Chain<ApplyAutoTags>().Resolve();
}
