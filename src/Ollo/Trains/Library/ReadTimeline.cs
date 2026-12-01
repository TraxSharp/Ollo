using Ollo.Audio;
using Ollo.Auth;
using Ollo.Catalog;
using Trax.Core.Functional;
using Trax.Core.Junction;
using Trax.Effect.Attributes;
using Trax.Effect.Services.ServiceTrain;

namespace Ollo.Trains.Library;

public class ReadTimeline(MeetingCatalog catalog, Summaries.ModelStatus models, SpeechTools tools) : Junction<TimelineInput, TimelineView>
{
    public override async Task<TimelineView> Run(TimelineInput input) =>
        (await catalog.Timeline(CancellationToken).ConfigureAwait(false)) with { Models = models.Models(), SpeechToolsReady = tools.Ready };
}
