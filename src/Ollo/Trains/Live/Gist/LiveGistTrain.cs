using Ollo.Trains.Live.Gist.Junctions;
using Trax.Core.Functional;
using Trax.Effect.Services.ServiceTrain;

namespace Ollo.Trains.Live.Gist;

/// <summary>A short "so far" of a meeting still being recorded, from the chat model. Run by <see cref="Ollo.Live.LiveTagger"/>.</summary>
public class LiveGistTrain : ServiceTrain<LiveSoFar, LiveGist>, ILiveGistTrain
{
    protected override Task<Either<Exception, LiveGist>> Junctions() => Chain<AskGist>().Resolve();
}
