using Ollo.Index;
using Trax.Core.Functional;
using Trax.Effect.Services.EffectJunction;

namespace Ollo.Trains.Summarize.Junctions;

/// <summary>Builds the meeting's search index (without an embedding model, there is none, and search goes by words).</summary>
public class IndexMeeting(MeetingIndexer indexer, ILogger<IndexMeeting> log) : EffectJunction<Review, Unit>
{
    public override async Task<Unit> Run(Review input)
    {
        input.Index = await Checking
            .Try(input, "the search index", log, () => indexer.Build(input.Sha256, input.Turns, input.Notes, CancellationToken))
            .ConfigureAwait(false);
        return Unit.Default;
    }
}
