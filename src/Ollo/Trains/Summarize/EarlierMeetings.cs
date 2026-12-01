using Ollo.Audio;
using Ollo.Catalog;
using Ollo.Machines;
using Ollo.Summaries;

namespace Ollo.Trains.Summarize;

/// <summary>Finds the meetings of a project before this one, newest first: what follow-ups and reversals compare with.</summary>
public sealed class EarlierMeetings(MeetingCatalog catalog, MeetingPaths paths)
{
    public async Task<IReadOnlyList<EarlierMeeting>> Of(Review review, int most, CancellationToken ct)
    {
        if (review.ProjectKey is null)
            return [];
        var view = await catalog.Timeline(ct).ConfigureAwait(false);
        var corrector = await catalog.Corrector(ct).ConfigureAwait(false);
        var found = new List<EarlierMeeting>();
        foreach (var m in view.Meetings.Where(m =>
                     string.Equals(m.ProjectKey, review.ProjectKey, StringComparison.Ordinal)
                     && !string.Equals(m.Sha256, review.Sha256, StringComparison.Ordinal)
                     && string.Equals(m.State, nameof(MeetingState.Summarized), StringComparison.Ordinal)
                     && (m.RecordedAt ?? m.AnnouncedAt) < review.RecordedAt))
        {
            if (found.Count >= most)
                break;
            if (corrector.Fix(await Stored.Read(paths.Summary(m.Sha256), ct).ConfigureAwait(false)) is not { } summary)
                continue;
            var title = m.Title ?? Path.GetFileNameWithoutExtension(m.FileName);
            found.Add(new EarlierMeeting(m.Sha256, title, m.RecordedAt ?? m.AnnouncedAt, Reviewing.WithoutDismissed(summary.Notes, m.Reviewed), new HashSet<string>(m.Done, StringComparer.OrdinalIgnoreCase)));
        }
        return found;
    }
}
