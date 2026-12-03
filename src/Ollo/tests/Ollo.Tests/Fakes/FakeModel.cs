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

    /// <summary>Holds every chat completion until it completes, but the typed questions of <see cref="AnswersChatDecisions"/>.</summary>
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

    /// <summary>
    /// Opt-in, ahead of <see cref="Decide"/>: answers one System One question from the state it is about (as JSON), its
    /// id and the question as sent; null leaves it to <see cref="Decide"/> or the default.
    /// </summary>
    public Func<string, string, JsonObject, JsonObject?>? DecideWith { get; set; }

    /// <summary>
    /// Opt-in: the chat model answers typed questions (<c>ChatModelDecider</c>, when no decision model is set) the
    /// way <c>/systemone</c> would, through <see cref="DecideWith"/>, <see cref="Decide"/> or the defaults, and records
    /// each such request in <see cref="ChatDecisions"/>.
    /// </summary>
    public bool AnswersChatDecisions { get; set; }

    /// <summary>The data and question keys of every typed question request put to the chat model (<see cref="AnswersChatDecisions"/>).</summary>
    public ConcurrentQueue<(string State, string[] Questions)> ChatDecisions { get; } = new();

    /// <summary>The whole request of each of <see cref="ChatDecisions"/>: the model it was asked of, its options.</summary>
    public ConcurrentQueue<JsonObject> ChatDecisionRequests { get; } = new();

    /// <summary>Opt-in: what a live "Catch me up" recap says (the chat completion that asks for <c>recap</c>).</summary>
    public string? Recap { get; set; }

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

        var user = body["messages"]?[1]?["content"]?.GetValue<string>() ?? "";
        var system = body["messages"]?[0]?["content"]?.GetValue<string>() ?? "";
        if (AnswersChatDecisions && Asked(body) is { } asked && system.StartsWith("You answer typed questions", StringComparison.Ordinal))
        {
            ChatDecisionRequests.Enqueue(body);
            return Reasoned(ChatDecision(user, asked));
        }
        if (Hold is { } hold)
            await hold.ConfigureAwait(false);
        if (Asked(body) is { } schema)
        {
            if (Recap is { } recap && schema["properties"]?["recap"] is not null)
                return Reasoned(new JsonObject { ["recap"] = recap }.ToJsonString());
        }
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
        return Reasoned(notes);
    }

    private static HttpResponseMessage Reasoned(string answer) =>
        Json(new JsonObject
        {
            ["choices"] = new JsonArray(new JsonObject
            {
                ["finish_reason"] = "stop",
                ["message"] = new JsonObject { ["content"] = "", ["reasoning_content"] = answer },
            }),
        });

    /// <summary>The JSON schema a chat completion asks its answer to follow, if any.</summary>
    private static JsonObject? Asked(JsonObject body) => body["response_format"]?["json_schema"]?["schema"] as JsonObject;

    /// <summary>
    /// A chat decision: one answer per property of the schema, from the question's part of the data (<c>s1</c>… when
    /// several requests were merged, else the whole data), in the chat form.
    /// </summary>
    private string ChatDecision(string user, JsonObject schema)
    {
        const string Marker = "\n\nQuestions:\n";
        var at = user.IndexOf(Marker, StringComparison.Ordinal);
        var data = user[..at].Replace("Data:\n", "", StringComparison.Ordinal);
        var state = JsonNode.Parse(data);
        var keys = (schema["properties"] as JsonObject)?.Select(p => p.Key).ToArray() ?? [];
        ChatDecisions.Enqueue((data, keys));
        var questions = JsonNode.Parse(user[(at + Marker.Length)..]) as JsonObject ?? [];
        var answer = new JsonObject();
        foreach (var key in keys)
        {
            var dot = key.IndexOf('.', StringComparison.Ordinal);
            var merged = dot > 0 && key.StartsWith('s') && state?[key[..dot]] is not null;
            var part = merged ? state?[key[..dot]] : state;
            var id = merged ? key[(dot + 1)..] : key;
            var q = questions[key] as JsonObject ?? [];
            var asked = q["options"] is JsonArray options
                ? new JsonObject { ["type"] = "choice", ["criteria"] = new JsonObject(options.Select(o => KeyValuePair.Create(o?["name"]?.GetValue<string>() ?? "", (JsonNode?)new JsonObject()))) }
                : new JsonObject { ["type"] = "noul" };
            var a = DecideWith?.Invoke(part?.ToJsonString() ?? "", id, asked) ?? Decide?.Invoke(id, asked) ?? Default(asked);
            answer[key] = string.Equals(a["type"]?.GetValue<string>(), "choice", StringComparison.Ordinal)
                ? new JsonObject { ["choice"] = a["choice"]?.DeepClone(), ["confidence"] = a["confidence"]?.DeepClone() }
                : new JsonObject { ["probability"] = a["noul"]?.DeepClone() };
        }
        return answer.ToJsonString();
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
                answers[key] = DecideWith?.Invoke(state, key, q) ?? Decide?.Invoke(key, q) ?? Default(q);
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
