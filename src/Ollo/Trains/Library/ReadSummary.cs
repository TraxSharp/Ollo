using System.Text.Json;
using Ollo.Audio;
using Ollo.Summaries;
using Trax.Core.Junction;

namespace Ollo.Trains.Library;

public class ReadSummary(MeetingPaths paths, Catalog.MeetingCatalog catalog) : Junction<SummaryInput, SummaryView>
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { RespectNullableAnnotations = true, RespectRequiredConstructorParameters = true };

    private static readonly SummaryView NotReady = new() { Ready = false, Decisions = [], ActionItems = [], Questions = [] };

    public override async Task<SummaryView> Run(SummaryInput input)
    {
        if (!MeetingPaths.IsSha256(input.Sha256))
            return NotReady;
        var corrector = await catalog.Corrector(CancellationToken).ConfigureAwait(false);
        var summary = corrector.Fix(await Read(paths.Summary(input.Sha256)).ConfigureAwait(false));
        if (summary is null)
            return NotReady;
        var n = summary.Notes;
        var entry = await catalog.EntryOfMeeting(input.Sha256, CancellationToken).ConfigureAwait(false);
        return new SummaryView
        {
            Ready = true,
            Gist = n.Gist,
            Summary = n.Summary,
            Type = n.Type,
            TypeName = n.TypeName,
            Sections = n.Sections ?? [],
            Decisions = n.Decisions,
            DecisionNotes = Views.Decisions(n),
            ActionItems = n.ActionItems.Select(a => new ActionItemView { Owner = a.Owner, Task = a.Task, At = a.Evidence?.At, Maybe = a.Evidence?.Maybe == true }).ToList(),
            Questions = n.Questions,
            Model = summary.Model,
            Where = summary.Where ?? "local",
            Provider = summary.Provider,
            MadeAt = summary.MadeAt,
            FollowUps = summary.FollowUps ?? [],
            Reversals = summary.Reversals ?? [],
            Skipped = summary.Skipped ?? [],
            SuggestedTitle = n.Title,
            SuggestedProject = summary.SuggestedProject,
            Reviewed = entry?.Reviewed ?? [],
        };
    }

    /// <summary>The summary file, or null when there is none or it does not parse (written half, say).</summary>
    private async Task<MeetingSummary?> Read(string path)
    {
        if (!File.Exists(path))
            return null;
        try
        {
            var stream = File.OpenRead(path);
            await using (stream.ConfigureAwait(false))
                return await JsonSerializer.DeserializeAsync<MeetingSummary>(stream, Json, CancellationToken).ConfigureAwait(false);
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
