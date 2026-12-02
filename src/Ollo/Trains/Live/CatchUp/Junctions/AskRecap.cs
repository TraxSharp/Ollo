using System.Text.Json.Nodes;
using Ollo.Summaries;
using Trax.Effect.Services.EffectJunction;

namespace Ollo.Trains.Live.CatchUp.Junctions;

public class AskRecap(ModelClient model) : EffectJunction<CatchUpAsk, CatchUpRecap>
{
    private const string System = """
        Someone in a meeting that is still going looked away for a few minutes. From this stretch of its live
        transcript (speech recognition, so expect misheard words; "You" is the person recording, "Call" everyone else),
        catch them up in at most four short lines of plain text: what was said, what was decided or agreed, and any
        question waiting for them. No preamble.
        """;

    private static readonly JsonObject Schema = new()
    {
        ["type"] = "object",
        ["properties"] = new JsonObject { ["recap"] = new JsonObject { ["type"] = "string" } },
        ["required"] = new JsonArray("recap"),
    };

    public override async Task<CatchUpRecap> Run(CatchUpAsk input) =>
        await model.Ask<CatchUpRecap>(System, $"The stretch they missed:\n{input.Lines}", Schema, 1500, CancellationToken).ConfigureAwait(false);
}
