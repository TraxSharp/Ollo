using Ollo.Catalog;
using Ollo.Cloud;
using Trax.Effect.Services.EffectJunction;

namespace Ollo.Trains.Summarize.Junctions;

/// <summary>Starts checking the notes: the meeting's project and date, which earlier meetings are compared by.</summary>
public class StartReview(MeetingCatalog catalog, ModelPlace place) : EffectJunction<SummaryDraft, Review>
{
    public override async Task<Review> Run(SummaryDraft input)
    {
        var view = await catalog.Timeline(CancellationToken).ConfigureAwait(false);
        var meeting = view.Meetings.First(m => string.Equals(m.Sha256, input.Sha256, StringComparison.Ordinal));
        return new Review
        {
            Sha256 = input.Sha256,
            Notes = input.Notes,
            Parts = input.Parts,
            Turns = input.Turns,
            ProjectKey = meeting.ProjectKey,
            RecordedAt = meeting.RecordedAt ?? meeting.AnnouncedAt,
            Route = place.Route,
        };
    }
}
