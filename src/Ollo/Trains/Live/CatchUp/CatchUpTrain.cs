using Ollo.Trains.Live.CatchUp.Junctions;
using Trax.Core.Functional;
using Trax.Effect.Services.ServiceTrain;

namespace Ollo.Trains.Live.CatchUp;

/// <summary>
/// "Catch me up": a recap of the last few minutes of a meeting still being recorded, from the chat model, only when
/// asked (POST /live/{id}/catch-up). Run by <see cref="Ollo.Live.LiveTagger"/>; not on the schema.
/// </summary>
public class CatchUpTrain : ServiceTrain<CatchUpAsk, CatchUpRecap>, ICatchUpTrain
{
    protected override Task<Either<Exception, CatchUpRecap>> Junctions() => Chain<AskRecap>().Resolve();
}
