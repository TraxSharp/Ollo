using Ollo.Trains.Live.Label.Junctions;
using Trax.Core.Functional;
using Trax.Effect.Services.ServiceTrain;

namespace Ollo.Trains.Live.Label;

/// <summary>
/// Records that you kept or dismissed an item of the live agenda. The run itself is the record: its input (which run's
/// decision, what kind, kept or not) is one of the few the run history keeps (<see cref="Ollo.History.RunHistory"/>),
/// beside that run's <c>trax.decision</c> rows, as Review's choices are labelled data for the checks after a summary.
/// Run by <c>POST /live/{id}/agenda/{item}</c>; not on the schema.
/// </summary>
public class LabelLiveItemTrain : ServiceTrain<LiveItemLabel, LiveItemLabel>, ILabelLiveItemTrain
{
    protected override Task<Either<Exception, LiveItemLabel>> Junctions() => Chain<KeepLabel>().Resolve();
}
