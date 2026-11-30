using System.Text.Json.Nodes;
using Ollo.Summaries;
using Trax.Effect.Services.EffectJunction;

namespace Ollo.Trains.Live.Gist.Junctions;

public class AskGist(ModelClient model) : EffectJunction<LiveSoFar, LiveGist>
{
    private const string System = """
        You keep a running summary of a meeting that is still going, from its live transcript (speech recognition, so
        expect misheard words; "You" is the person recording, "Call" everyone else). Write at most three short lines of
        plain text: what has been covered, and what has been decided or agreed so far. No preamble.
        """;

    private static readonly JsonObject Schema = new()
    {
        ["type"] = "object",
        ["properties"] = new JsonObject { ["gist"] = new JsonObject { ["type"] = "string" } },
        ["required"] = new JsonArray("gist"),
    };

    public override async Task<LiveGist> Run(LiveSoFar input) =>
        await model.Ask<LiveGist>(System, $"Live transcript so far:\n{input.Lines}", Schema, 1500, CancellationToken).ConfigureAwait(false);
}
