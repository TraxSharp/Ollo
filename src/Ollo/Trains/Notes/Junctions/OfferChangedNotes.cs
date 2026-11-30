using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Ollo.Audio;
using Ollo.Catalog;
using Ollo.Machines;
using Ollo.Obsidian;
using Ollo.Summaries;
using Ollo.Trains.Commands;
using Ollo.Trains.Transcribe;
using Microsoft.Extensions.Options;
using Trax.Effect.Services.EffectJunction;
using Trax.StateMachine.Persistence;

namespace Ollo.Trains.Notes.Junctions;

public class OfferChangedNotes(IMachineInstances instances, MeetingCatalog catalog, MeetingPaths paths, IOptions<OlloOptions> options, TimeProvider clock)
    : EffectJunction<ExportNotesInput, ExportNotesOutput>
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        RespectNullableAnnotations = false,
        RespectRequiredConstructorParameters = false,
    };

    private static readonly HashSet<string> WithTranscript = new(StringComparer.Ordinal)
    {
        nameof(MeetingState.Transcribed),
        nameof(MeetingState.Summarizing),
        nameof(MeetingState.Summarized),
        nameof(MeetingState.SummarizeFailed),
    };

    public override async Task<ExportNotesOutput> Run(ExportNotesInput input)
    {
        var zone = Zones.Of(options.Value);
        var view = await catalog.Timeline(CancellationToken).ConfigureAwait(false);
        var notes = (await catalog.Notes(CancellationToken).ConfigureAwait(false))
            .GroupBy(n => n.Note.Sha256, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.First().Note, StringComparer.Ordinal);
        var projects = view.Projects.ToDictionary(p => p.Key, p => p.Name, StringComparer.Ordinal);
        var corrector = await catalog.Corrector(CancellationToken).ConfigureAwait(false);

        var offered = 0;
        var meetings = view.Meetings.Where(m => WithTranscript.Contains(m.State)).ToList();
        var fileNames = NoteWriter.FileNames(meetings, zone);
        foreach (var m in meetings)
        {
            var source = new NoteSource(
                m,
                m.ProjectKey is { } key && projects.TryGetValue(key, out var name) ? name : null,
                corrector.Fix(await Read<MeetingSummary>(paths.Summary(m.Sha256)).ConfigureAwait(false)),
                corrector.Fix(await Read<List<TranscriptLine>>(paths.TranscriptJson(m.Sha256)).ConfigureAwait(false) ?? [])
            );
            var text = NoteWriter.Render(source, zone);
            var hash = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
            var fileName = fileNames[m.Sha256];
            notes.TryGetValue(m.Sha256, out var last);
            if (last is not null && string.Equals(last.Hash, hash, StringComparison.Ordinal) && string.Equals(last.FileName, fileName, StringComparison.Ordinal))
                continue;

            var path = paths.Note(m.Sha256);
            Directory.CreateDirectory(Path.GetDirectoryName(path) ?? ".");
            await File.WriteAllTextAsync(path + ".tmp", text, CancellationToken).ConfigureAwait(false);
            File.Move(path + ".tmp", path, overwrite: true);

            if (last is null)
                await instances
                    .Start<NoteMachine>(NoteMachine.KeyFor(m.Sha256), NoteMachine.ContextFor(m.Sha256, 1, hash, fileName), CancellationToken)
                    .ConfigureAwait(false);
            else
                await Advance
                    .Fire<NoteMachine>(
                        instances,
                        NoteMachine.KeyFor(m.Sha256),
                        nameof(NoteTrigger.Offer),
                        Advance.Input(new NoteOfferInput { Version = last.Version + 1, Hash = hash, FileName = fileName }),
                        CancellationToken
                    )
                    .ConfigureAwait(false);
            offered++;
        }

        if (offered > 0)
            await File
                .WriteAllTextAsync(paths.NotesOutbox, clock.GetUtcNow().Ticks.ToString(CultureInfo.InvariantCulture), CancellationToken)
                .ConfigureAwait(false);
        return new ExportNotesOutput { Offered = offered };
    }

    private async Task<T?> Read<T>(string path)
        where T : class
    {
        if (!File.Exists(path))
            return null;
        var stream = File.OpenRead(path);
        await using (stream.ConfigureAwait(false))
            return await JsonSerializer.DeserializeAsync<T>(stream, Json, CancellationToken).ConfigureAwait(false);
    }
}
