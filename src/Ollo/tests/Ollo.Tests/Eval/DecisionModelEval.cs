using System.Text.Json;

namespace Ollo.Tests.Eval;

/// <summary>
/// The decision-model evaluation (docs/development.md): the labelled live ticks of <c>live-decisions.json</c> put to a
/// real model server through Ollo's own trains, deciders and batches, once per model and mode. Never part of the
/// default run: <c>bash ops/test/decision-eval.sh</c> runs it, reaching the model server through the egress proxy.
/// </summary>
/// <remarks>
/// Read from the environment: <c>OLLO_EVAL_URL</c> (the model server's /v1), <c>OLLO_EVAL_CHAT_MODEL</c>,
/// <c>OLLO_EVAL_MODELS</c> (comma-separated; the chat model's own name is today's path, any other is asked as
/// <c>Ollo:DecisionChatModel</c>), <c>OLLO_EVAL_MODES</c>, <c>OLLO_EVAL_SCENES</c> (some scenes only),
/// <c>OLLO_EVAL_TAG</c> (a word added to each model's name, to keep a variant's results apart), and
/// <c>OLLO_EVAL_OUT</c>, where each model's records go as JSON and <c>report.md</c> is written from every JSON there.
/// </remarks>
[TestFixture]
[Explicit("Asks a real model server: bash ops/test/decision-eval.sh")]
[Category("DecisionEval")]
public class DecisionModelEval
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true,
    };

    private static string Env(string name, string fallback) => Environment.GetEnvironmentVariable(name) is { Length: > 0 } v ? v.Trim() : fallback;

    private static List<string> List(string value) => [.. value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)];

    private static string Slug(string model) => new([.. model.Select(c => char.IsAsciiLetterOrDigit(c) || c == '.' ? c : '-')]);

    [Test]
    public async Task Run()
    {
        var url = Env("OLLO_EVAL_URL", "http://host.docker.internal:1234/v1");
        var chat = Env("OLLO_EVAL_CHAT_MODEL", "qwen/qwen3.6-35b-a3b");
        var modes = List(Env("OLLO_EVAL_MODES", string.Join(',', EvalRunner.Modes)));
        var tag = Env("OLLO_EVAL_TAG", "");
        var outDir = Env("OLLO_EVAL_OUT", Path.Combine(TestContext.CurrentContext.WorkDirectory, "decision-eval"));
        var scenes = EvalSet.Load(Path.Combine(TestContext.CurrentContext.TestDirectory, "Eval", "live-decisions.json"), List(Env("OLLO_EVAL_SCENES", "")).ToHashSet(StringComparer.Ordinal));
        Directory.CreateDirectory(outDir);
        foreach (var model in List(Env("OLLO_EVAL_MODELS", chat)))
        {
            var records = await Evaluate(url, chat, model, tag, modes, scenes).ConfigureAwait(false);
            var file = Path.Combine(outDir, Slug(tag.Length == 0 ? model : $"{model}-{tag}") + ".json");
            await File.WriteAllTextAsync(file, JsonSerializer.Serialize(records, Json)).ConfigureAwait(false);
        }
        var all = new List<EvalRecord>();
        foreach (var file in Directory.GetFiles(outDir, "*.json").Order(StringComparer.Ordinal))
            all.AddRange(JsonSerializer.Deserialize<List<EvalRecord>>(await File.ReadAllTextAsync(file).ConfigureAwait(false), Json) ?? []);
        var report = EvalReport.Markdown(all, "Decision models on Ollo's live questions");
        await File.WriteAllTextAsync(Path.Combine(outDir, "report.md"), report).ConfigureAwait(false);
        await TestContext.Out.WriteLineAsync(report).ConfigureAwait(false);
    }

    private static async Task<List<EvalRecord>> Evaluate(string url, string chat, string model, string tag, IReadOnlyList<string> modes, IReadOnlyList<EvalScene> scenes)
    {
        var own = string.Equals(model, chat, StringComparison.Ordinal) ? null : model;
        var label = (own is null ? $"{model} (chat model)" : model) + (tag.Length == 0 ? "" : $" [{tag}]");
        var host = new EvalHost(url, chat, own);
        await using (host.ConfigureAwait(false))
        {
            var runner = new EvalRunner(host, label);
            // One request first, so loading the model and filling its cache don't count against the first batch.
            await runner.Batch("warm-up", 1, [scenes[0].First[0]], CancellationToken.None).ConfigureAwait(false);
            var records = new List<EvalRecord>();
            foreach (var mode in modes)
            {
                records.AddRange(await runner.Run(mode, scenes, CancellationToken.None).ConfigureAwait(false));
                await TestContext.Out.WriteLineAsync($"{label} {mode}: done").ConfigureAwait(false);
            }
            return records;
        }
    }
}
