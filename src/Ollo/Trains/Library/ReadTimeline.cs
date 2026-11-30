using Ollo.Auth;
using Ollo.Catalog;
using Trax.Core.Functional;
using Trax.Core.Junction;
using Trax.Effect.Attributes;
using Trax.Effect.Services.ServiceTrain;

namespace Ollo.Trains.Library;

public class ReadTimeline(MeetingCatalog catalog) : Junction<TimelineInput, TimelineView>
{
    public override Task<TimelineView> Run(TimelineInput input) => catalog.Timeline(CancellationToken);
}
