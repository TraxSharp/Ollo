using System.Collections.Concurrent;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Ollo.Tests.Fakes;

/// <summary>
/// Stands in for the model server (llama-server's router, or LM Studio): lists the model while <see cref="Up"/>, answers
/// each chat completion with notes in <c>reasoning_content</c> (where LM Studio puts a structured answer), or with
/// <see cref="Answer"/> when set; answers <c>/systemone</c> as Nimble would, from <see cref="Decide"/>; and
/// <c>/embeddings</c> with a vector of each text's words, so texts that share words come out alike. With
/// <see cref="Studio"/>, it is LM Studio loading the model only when asked: its own <c>/api/v1/models</c>, load and
/// unload, and <c>/v1/models</c> lists the model only while it is loaded.
/// </summary>
public sealed class FakeModel : HttpMessageHandler
{
    public const string DecisionModel = "nimble-test-1";
    public const string EmbeddingModel = "embedding-test-1";

    public bool Up { get; set; } = true;

    /// <summary>LM Studio's own API, with the model downloaded and loaded only when asked.</summary>
    public bool Studio { get; set; }

    /// <summary>With <see cref="Studio"/>: whether the model is loaded now.</summary>
    public bool Loaded { get; set; }

    private int _loads;
    private int _unloads;

    /// <summary>How many times the model was loaded and unloaded.</summary>
    public int Loads => Volatile.Read(ref _loads);

    public int Unloads => Volatile.Read(ref _unloads);

    /// <summary>Holds every chat completion until it completes.</summary>
    public Task? Hold { get; set; }

    /// <summary>Replaces the notes the model answers with (say, something that is not JSON).</summary>
    public string? Answer { get; set; }

    /// <summary>The notes' decisions and action items cite these turns.</summary>
    public int[] Cites { get; set; } = [1];

    /// <summary>
    /// Answers one System One question (its id, and the question as sent): a probability for a yes/no, an option for a
    /// choice. By default every yes/no is 0.9 and every choice its first option, at 0.9.
    /// </summary>
    public Func<string, JsonObject, JsonObject>? Decide { get; set; }

    /// <summary>The sections the notes answer with (a meeting type's), when set.</summary>
    public JsonNode? Sections { get; set; }

    /// <summary>
    /// Without <see cref="Sections"/>: answers every section the system prompt asks for (a meeting type's, after its
    /// "Meeting type:" line) with one point, "&lt;section&gt; from the meeting", so any type, yours too, gets its own.
    /// </summary>
    public bool SectionsFromPrompt { get; set; }

    public ConcurrentQueue<string> Prompts { get; } = new();

    /// <summary>The system prompt of every chat completion, in order.</summary>
    public ConcurrentQueue<string> Systems { get; } = new();

    /// <summary>The states and question ids of every System One request.</summary>
    public ConcurrentQueue<(string State, string[] Questions)> Decisions { get; } = new();

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        if (!Up)
            return new HttpResponseMessage(HttpStatusCode.ServiceUnavailable);
        var path = request.RequestUri?.AbsolutePath ?? "";
        if (Studio && path.StartsWith("/api/v1/", StringComparison.Ordinal))
            return Json(LMStudio(path));
        if (path.EndsWith("/models", StringComparison.Ordinal))
            return Json(new JsonObject { ["data"] = Studio && !Loaded ? new JsonArray() : new JsonArray(new JsonObject { ["id"] = "qwen3.6-35b-a3b" }) });

        var body = JsonNode.Parse(await (request.Content?.ReadAsStringAsync(cancellationToken) ?? Task.FromResult("{}")).ConfigureAwait(false))?.AsObject() ?? [];
        if (path.EndsWith("/systemone", StringComparison.Ordinal))
            return Json(SystemOne(body));
        if (path.EndsWith("/embeddings", StringComparison.Ordinal))
            return Json(Embeddings(body));

        if (Hold is { } hold)
            await hold.ConfigureAwait(false);
        var user = body["messages"]?[1]?["content"]?.GetValue<string>() ?? "";
        var system = body["messages"]?[0]?["content"]?.GetValue<string>() ?? "";
        Prompts.Enqueue(user);
        Systems.Enqueue(system);
        var notes = Answer ?? JsonSerializer.Serialize(new
        {
            sections = Sections?.DeepClone() ?? (SectionsFromPrompt ? PromptSections(system) : null),
            title = "Fake meeting title",
            gist = $"Notes {Prompts.Count}",
            summary = "They talked.",
            decisions = new[] { new { text = "Ship it", turns = Cites } },
            actionItems = new[] { new { owner = "You", task = "Send the notes", turns = Cites } },
            questions = Array.Empty<string>(),
            tags = new[] { "Budget", "q3 roadmap" },
            misheard = Array.Empty<object>(),
        });
        return Json(new JsonObject
        {
            ["choices"] = new JsonArray(new JsonObject
            {
                ["finish_reason"] = "stop",
                ["message"] = new JsonObject { ["content"] = "", ["reasoning_content"] = notes },
            }),
        });
    }

    /// <summary>One point for each section listed under the system prompt's "Meeting type:" line; null when it has none.</summary>
    private static JsonObject? PromptSections(string system)
    {
        var at = system.IndexOf("\nMeeting type: ", StringComparison.Ordinal);
        if (at < 0)
            return null;
        var sections = new JsonObject();
        foreach (var line in system[at..].Split('\n').Where(l => l.StartsWith("- ", StringComparison.Ordinal)))
        {
            var name = line[2..].Split(':')[0].Trim();
            sections[name] = new JsonArray(JsonValue.Create($"{name} from the meeting"));
        }
        return sections;
    }

    private JsonObject LMStudio(string path)
    {
        if (string.Equals(path, "/api/v1/models/load", StringComparison.Ordinal))
        {
            Interlocked.Increment(ref _loads);
            Loaded = true;
        }
        else if (string.Equals(path, "/api/v1/models/unload", StringComparison.Ordinal))
        {
            Interlocked.Increment(ref _unloads);
            Loaded = false;
        }
        var instances = Loaded ? new JsonArray(new JsonObject { ["id"] = "qwen/qwen3.6-35b-a3b" }) : new JsonArray();
        return new JsonObject { ["models"] = new JsonArray(new JsonObject { ["key"] = "qwen/qwen3.6-35b-a3b", ["loaded_instances"] = instances }) };
    }

    private JsonObject SystemOne(JsonObject body)
    {
        var questions = body["questions"]?.AsObject() ?? [];
        var state = body["state"] is JsonValue v && v.TryGetValue<string>(out var s) ? s : body["state"]?.ToJsonString() ?? "";
        Decisions.Enqueue((state, questions.Select(q => q.Key).ToArray()));
        var answers = new JsonObject();
        foreach (var (key, question) in questions)
            if (question is JsonObject q)
                answers[key] = Decide?.Invoke(key, q) ?? Default(q);
        return new JsonObject { ["model"] = body["model"]?.GetValue<string>(), ["answers"] = answers };
    }

    private static JsonObject Default(JsonObject question) =>
        question["type"]?.GetValue<string>() switch
        {
            "noul" => new JsonObject { ["type"] = "noul", ["noul"] = 0.9 },
            "choice" => new JsonObject
            {
                ["type"] = "choice",
                ["choice"] = question["criteria"] is JsonObject options ? options.Select(o => o.Key).FirstOrDefault("") : "",
                ["confidence"] = 0.9,
            },
            _ => new JsonObject { ["type"] = "score", ["score"] = 0, ["confidence"] = 0.9 },
        };

    /// <summary>A 64-wide bag of words per text (the instruction in front of a query is dropped), at length 1.</summary>
    private static JsonObject Embeddings(JsonObject body)
    {
        var texts = body["input"]?.AsArray().Select(t => t?.GetValue<string>() ?? "").ToList() ?? [];
        var data = new JsonArray();
        for (var i = 0; i < texts.Count; i++)
        {
            var text = texts[i].Contains("\nQuery: ", StringComparison.Ordinal) ? texts[i][(texts[i].IndexOf("\nQuery: ", StringComparison.Ordinal) + 8)..] : texts[i];
            var v = new double[64];
            foreach (var word in text.ToLowerInvariant().Split([' ', '\n', '.', ',', ':', '#', '[', ']'], StringSplitOptions.RemoveEmptyEntries).Where(w => w.Length > 3))
                v[(word.Aggregate(17, (h, c) => (h * 31) + c) & int.MaxValue) % 64] += 1;
            var length = Math.Sqrt(v.Sum(x => x * x));
            data.Add(new JsonObject { ["index"] = i, ["embedding"] = new JsonArray([.. v.Select(x => (JsonNode)(length == 0 ? 0 : x / length))]) });
        }
        return new JsonObject { ["data"] = data };
    }

    private static HttpResponseMessage Json(JsonObject body) =>
        new(HttpStatusCode.OK) { Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json") };
}
