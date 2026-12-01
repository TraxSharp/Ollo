using Ollo.Trains.Restore.Junctions;
using Trax.Core.Functional;
using Trax.Effect.Services.ServiceTrain;

namespace Ollo.Trains.Restore;

/// <summary>
/// Invoked by the Meeting machine's <c>Restoring</c> states, never by a caller: a meeting brought back from its
/// Obsidian note (<c>noteImported</c>) has its transcript and summary written already; this checks they read.
/// </summary>
public class RestoreMeetingTrain : ServiceTrain<RestoreMeetingInput, RestoreMeetingOutput>, IRestoreMeetingTrain
{
    protected override Task<Either<Exception, RestoreMeetingOutput>> Junctions() => Chain<CheckRestored>().Resolve();
}
