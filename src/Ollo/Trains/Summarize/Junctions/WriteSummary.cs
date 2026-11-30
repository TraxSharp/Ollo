using System.Text;
using System.Text.Json;
using Ollo.Audio;
using Ollo.Summaries;
using Trax.Effect.Services.EffectJunction;

namespace Ollo.Trains.Summarize.Junctions;

/// <summary>Writes the summary as JSON (for the page) and Markdown (the note), named by the hash.</summary>
public class WriteSummary(MeetingPaths paths, ModelClient model, TimeProvider clock) : EffectJunction<SummaryDraft, SummarizeOutput>
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true, RespectNullableAnnotations = true, RespectRequiredConstructorParameters = true };

    public override async Task<SummarizeOutput> Run(SummaryDraft input)
    {
        var summary = new MeetingSummary { Notes = input.Notes, Model = model.Model, Parts = input.Parts, MadeAt = clock.GetUtcNow() };
        var path = paths.Summary(input.Sha256);
        Directory.CreateDirectory(Path.GetDirectoryName(path) ?? ".");
        await File.WriteAllTextAsync(path, JsonSerializer.Serialize(summary, Json), CancellationToken).ConfigureAwait(false);
        await File.WriteAllTextAsync(paths.SummaryMarkdown(input.Sha256), Markdown(input.Notes), CancellationToken).ConfigureAwait(false);
        return new SummarizeOutput { Gist = input.Notes.Gist.Trim(), Parts = input.Parts };
    }

    public static string Markdown(MeetingNotes notes)
    {
        var sb = new StringBuilder();
        sb.Append("> ").Append(notes.Gist.Trim()).Append("\n\n").Append(notes.Summary.Trim()).Append('\n');
        Section(sb, "Decisions", notes.Decisions);
        Section(sb, "Action items", notes.ActionItems.Select(a => $"**{a.Owner}**: {a.Task}").ToList());
        Section(sb, "Open questions", notes.Questions);
        return sb.ToString();
    }

    private static void Section(StringBuilder sb, string title, IReadOnlyList<string> items)
    {
        if (items.Count == 0)
            return;
        sb.Append("\n## ").Append(title).Append('\n');
        foreach (var item in items)
            sb.Append("- ").Append(item.Trim()).Append('\n');
    }
}
