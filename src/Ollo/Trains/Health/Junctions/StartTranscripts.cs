using System.Globalization;
using Ollo.Audio;
using Ollo.Catalog;
using Ollo.Machines;
using Ollo.Trains.Commands;
using Trax.Effect.Services.EffectJunction;
using Trax.StateMachine.Persistence;

namespace Ollo.Trains.Health.Junctions;

/// <summary>
/// Starts the transcription of every meeting that waited for the speech tools, once they are here (on a Mac, after the
/// app downloads them). Until then they wait, and the run's note says how many.
/// </summary>
public class StartTranscripts(IMachineInstances instances, MeetingCatalog catalog, SpeechTools tools) : EffectJunction<HealthOutput, HealthOutput>
{
    public override async Task<HealthOutput> Run(HealthOutput input)
    {
        var waiting = await catalog.MeetingsIn(MeetingState.WaitingForTools, CancellationToken).ConfigureAwait(false);
        if (waiting.Count == 0)
            return input;
        var missing = tools.Missing();
        if (missing.Count > 0)
            return input with { Note = Add(input.Note, string.Create(CultureInfo.InvariantCulture, $"{waiting.Count} waiting for the speech tools ({string.Join(", ", missing)})")) };

        var started = 0;
        foreach (var sha in waiting)
        {
            var answer = await Advance.Meeting(instances, sha, MeetingTrigger.ToolsReady, input: null, CancellationToken).ConfigureAwait(false);
            if (answer.Problem is null)
                started++;
        }
        return input with { Note = Add(input.Note, string.Create(CultureInfo.InvariantCulture, $"started transcribing {started} that waited for the speech tools")) };
    }

    private static string Add(string? note, string more) => string.IsNullOrEmpty(note) ? more : $"{note}; {more}";
}
