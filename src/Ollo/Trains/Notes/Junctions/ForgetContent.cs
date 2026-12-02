using Ollo.History;
using Trax.Effect.Services.EffectJunction;

namespace Ollo.Trains.Notes.Junctions;

/// <summary>
/// Before each export, clears the copies of meetings' words the database still holds outside the meetings' own records
/// (<see cref="RunContent"/>): the gist and file name a finished summary run left for its meeting, and a meeting
/// discarded since the last export.
/// </summary>
public class ForgetContent(RunContent content) : EffectJunction<ExportNotesInput, ExportNotesInput>
{
    public override async Task<ExportNotesInput> Run(ExportNotesInput input)
    {
        await content.Forget(CancellationToken).ConfigureAwait(false);
        return input;
    }
}
