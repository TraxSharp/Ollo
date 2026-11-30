using Ollo.Audio;
using Ollo.Catalog;
using Ollo.Machines;
using Ollo.Summaries;
using Ollo.Trains.Commands;
using Trax.Effect.Services.EffectJunction;
using Trax.StateMachine.Persistence;

namespace Ollo.Trains.Health.Junctions;

/// <summary>
/// Adds each summary's topic tags to its meeting's entry, once: a tag the summarizer suggested before (and you may have
/// removed) is never added again, and a meeting keeps at most <see cref="EntryLimits.Tags"/> tags.
/// </summary>
public class ApplyAutoTags(IMachineInstances instances, MeetingCatalog catalog, MeetingPaths paths) : EffectJunction<HealthOutput, HealthOutput>
{
    public override async Task<HealthOutput> Run(HealthOutput input)
    {
        var view = await catalog.Timeline(CancellationToken).ConfigureAwait(false);
        foreach (var m in view.Meetings.Where(m => string.Equals(m.State, nameof(MeetingState.Summarized), StringComparison.Ordinal)))
        {
            var summary = await Stored.Read(paths.Summary(m.Sha256), CancellationToken).ConfigureAwait(false);
            var suggested = (summary?.Notes.Tags ?? []).Select(Stored.Tag).OfType<string>().Distinct(StringComparer.Ordinal).Take(5).ToList();
            var seen = new HashSet<string>(m.AutoTagged, StringComparer.OrdinalIgnoreCase);
            var fresh = suggested.Where(t => !seen.Contains(t)).ToList();
            if (fresh.Count == 0)
                continue;
            var have = new HashSet<string>(m.Tags, StringComparer.OrdinalIgnoreCase);
            var tags = m.Tags.Concat(fresh.Where(t => !have.Contains(t))).Take(EntryLimits.Tags).ToArray();
            await Library.Entries.Ensure(instances, m.Sha256, CancellationToken).ConfigureAwait(false);
            await Advance
                .Fire<EntryMachine>(
                    instances,
                    EntryMachine.KeyFor(m.Sha256),
                    nameof(EntryTrigger.AutoTag),
                    Advance.Input(new AutoTagInput { Tags = tags, AutoTagged = [.. m.AutoTagged, .. fresh] }),
                    CancellationToken
                )
                .ConfigureAwait(false);
        }
        return input;
    }
}
