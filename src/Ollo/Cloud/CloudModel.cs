using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Options;
using Ollo.Audio;

namespace Ollo.Cloud;

/// <summary>
/// The opt-in cloud model (<see cref="CloudSetup"/>): one structured answer, embeddings where the provider has them, and
/// a check that the key works. Anthropic is asked through its own Messages API with structured outputs; OpenAI and any
/// other OpenAI-compatible API through Chat Completions with a strict JSON schema.
/// </summary>
/// <remarks>
/// Only <see cref="Summaries.ModelClient"/> calls it, and only for a scope whose route is cloud (<see cref="ModelPlace"/>).
/// The key goes in a header, never in a URL or a log line. A 429, 529 or 5xx is retried after the provider's
/// Retry-After (or a short backoff), up to four tries; a wait of more than two minutes (a spend limit, say) is not
/// waited for. Up to <see cref="CloudSetup.MaxConcurrent"/> requests run at once.
/// </remarks>
public sealed class CloudModel(HttpClient http, CloudSetup setup, CloudStatus status, IOptions<OlloOptions> options, TimeProvider clock)
{
    /// <summary>The Messages API version Ollo is written against.</summary>
    public const string AnthropicVersion = "2026-10-21";

    private const int Tries = 4;

    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web)
    {
        RespectNullableAnnotations = false,
        RespectRequiredConstructorParameters = false,
    };

    /// <summary>The models that take Anthropic's server-side fallback on a refusal (its <c>"default"</c> routing).</summary>
    private static readonly HashSet<string> FallsBack = new(StringComparer.Ordinal)
    {
        "claude-fable-5-2", "claude-fable-5-1", "claude-opus-5-5", "claude-opus-5", "claude-sonnet-5-5",
    };

    public CloudSetup Setup => setup;

    public string ModelFor(CloudRole role) => role == CloudRole.Decision ? setup.DecisionModel : setup.Model;

    /// <summary>One answer constrained to <paramref name="schema"/>, read as <typeparamref name="T"/>.</summary>
    public async Task<T> Ask<T>(CloudRole role, string system, string user, JsonObject schema, int maxTokens, CancellationToken ct)
    {
        var strict = CloudSchema.Strict(schema);
        var (path, body) = setup.Api == CloudApi.Anthropic ? ("messages", Anthropic(role, system, user, strict, maxTokens)) : ("chat/completions", Chat(role, system, user, strict, maxTokens));
        var answer = await Send(path, body, ct).ConfigureAwait(false);
        var text = setup.Api == CloudApi.Anthropic ? AnthropicText(answer) : ChatText(answer);
        return JsonSerializer.Deserialize<T>(text, Web) ?? throw new InvalidDataException("The cloud model's answer was not what it was asked for.");
    }

    /// <summary>One vector per text, scaled to length 1, from the provider's embedding model; null when it has none.</summary>
    public async Task<float[][]?> Embed(IReadOnlyList<string> texts, CancellationToken ct)
    {
        if (setup.EmbeddingModel is not { } model)
            return null;
        if (texts.Count == 0)
            return [];
        var body = new JsonObject { ["model"] = model, ["input"] = new JsonArray([.. texts.Select(t => (JsonNode)t)]) };
        var answer = await Send("embeddings", body, ct).ConfigureAwait(false);
        if (answer["data"] is not JsonArray data || data.Count != texts.Count)
            throw new InvalidDataException("The cloud embedding model answered with the wrong number of vectors.");
        return data
            .OrderBy(d => d?["index"]?.GetValue<int>() ?? 0)
            .Select(d => Index.Vectors.Unit(d?["embedding"]?.AsArray().Select(v => v?.GetValue<float>() ?? 0F).ToArray() ?? []))
            .ToArray();
    }

    /// <summary>Asks the provider for its models (free), to see that it answers and takes the key; records what it saw.</summary>
    public async Task<bool> Check(CancellationToken ct)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(10));
        try
        {
            using var request = Request(HttpMethod.Get, "models", content: null);
            using var response = await http.SendAsync(request, timeout.Token).ConfigureAwait(false);
            status.Seen(response.IsSuccessStatusCode, Said(response.StatusCode), clock.GetUtcNow());
            return response.IsSuccessStatusCode;
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException)
        {
            status.Seen(connected: false, problem: $"{setup.Name} didn't answer ({e.GetType().Name}).", at: clock.GetUtcNow());
            return false;
        }
    }

    private JsonObject Anthropic(CloudRole role, string system, string user, JsonObject schema, int maxTokens)
    {
        var model = ModelFor(role);
        // Thinking is adaptive (and can't be turned off on Opus 5.5); it shares max_tokens with the answer, so room is left for it.
        var body = new JsonObject
        {
            ["model"] = model,
            ["max_tokens"] = Math.Min(64_000, maxTokens + (role == CloudRole.Decision ? 4_000 : 16_000)),
            ["system"] = system,
            ["messages"] = new JsonArray(new JsonObject { ["role"] = "user", ["content"] = user }),
            ["output_config"] = new JsonObject
            {
                ["effort"] = role == CloudRole.Decision ? "low" : "medium",
                ["format"] = new JsonObject { ["type"] = "json_schema", ["schema"] = schema },
            },
        };
        if (FallsBack.Contains(model))
            body["fallbacks"] = "default";
        return body;
    }

    private JsonObject Chat(CloudRole role, string system, string user, JsonObject schema, int maxTokens)
    {
        var body = new JsonObject
        {
            ["model"] = ModelFor(role),
            ["messages"] = new JsonArray(
                new JsonObject { ["role"] = "system", ["content"] = system },
                new JsonObject { ["role"] = "user", ["content"] = user }
            ),
            ["response_format"] = new JsonObject
            {
                ["type"] = "json_schema",
                ["json_schema"] = new JsonObject { ["name"] = "answer", ["strict"] = true, ["schema"] = schema },
            },
        };
        if (setup.Api == CloudApi.OpenAI)
        {
            // OpenAI's reasoning models: their reasoning counts toward max_completion_tokens, and they take no temperature.
            body["max_completion_tokens"] = maxTokens + (role == CloudRole.Decision ? 4_000 : 16_000);
            body["reasoning_effort"] = role == CloudRole.Decision ? "low" : "medium";
        }
        else
        {
            body["max_tokens"] = maxTokens;
            body["temperature"] = 0.2;
        }
        return body;
    }

    private static string AnthropicText(JsonObject answer)
    {
        var stop = answer["stop_reason"]?.GetValue<string>();
        if (string.Equals(stop, "refusal", StringComparison.Ordinal))
            throw new InvalidDataException("The cloud model declined to answer.");
        if (string.Equals(stop, "max_tokens", StringComparison.Ordinal))
            throw new InvalidDataException("The cloud model's answer was cut off at its length limit.");
        var text = string.Concat((answer["content"] as JsonArray ?? []).OfType<JsonObject>()
            .Where(b => string.Equals(b["type"]?.GetValue<string>(), "text", StringComparison.Ordinal))
            .Select(b => b["text"]?.GetValue<string>()));
        return string.IsNullOrWhiteSpace(text) ? throw new InvalidDataException("The cloud model answered with nothing.") : text;
    }

    private static string ChatText(JsonObject answer)
    {
        var choice = answer["choices"]?[0];
        var message = choice?["message"];
        if (message?["refusal"] is JsonValue refusal && refusal.TryGetValue<string>(out var why) && why.Length > 0)
            throw new InvalidDataException("The cloud model declined to answer.");
        if (string.Equals(choice?["finish_reason"]?.GetValue<string>(), "length", StringComparison.Ordinal))
            throw new InvalidDataException("The cloud model's answer was cut off at its length limit.");
        var text = new[] { message?["content"], message?["reasoning_content"] }
            .Select(n => n is JsonValue v && v.TryGetValue<string>(out var s) ? s : null)
            .FirstOrDefault(t => !string.IsNullOrWhiteSpace(t));
        return text ?? throw new InvalidDataException("The cloud model answered with nothing.");
    }

    /// <summary>Sends one request, retrying what the provider says to retry, and returns its JSON.</summary>
    private async Task<JsonObject> Send(string path, JsonObject body, CancellationToken ct)
    {
        await status.Slots.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            for (var attempt = 1; ; attempt++)
            {
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
                timeout.CancelAfter(setup.Timeout);
                using var request = Request(HttpMethod.Post, path, JsonContent.Create(body));
                using var response = await http.SendAsync(request, timeout.Token).ConfigureAwait(false);
                if (response.IsSuccessStatusCode)
                {
                    status.Seen(connected: true, problem: null, at: clock.GetUtcNow());
                    return await response.Content.ReadFromJsonAsync<JsonObject>(timeout.Token).ConfigureAwait(false)
                        ?? throw new InvalidDataException("The cloud model answered with nothing.");
                }
                var wait = Retry(response, attempt);
                if (wait is null)
                {
                    status.Seen(connected: false, problem: Said(response.StatusCode), at: clock.GetUtcNow());
                    throw new HttpRequestException(Said(response.StatusCode), inner: null, response.StatusCode);
                }
                await Task.Delay(wait.Value, clock, ct).ConfigureAwait(false);
            }
        }
        finally
        {
            status.Slots.Release();
        }
    }

    /// <summary>How long to wait before trying again, or null to give up: retried are 408, 409, 429, 5xx and 529, up to <see cref="Tries"/>.</summary>
    public static TimeSpan? Retry(HttpResponseMessage response, int attempt)
    {
        var code = (int)response.StatusCode;
        if (attempt >= Tries || !(code is 408 or 409 or 429 || code >= 500))
            return null;
        var after = response.Headers.RetryAfter;
        // Retry-After in seconds, or as a date (read against the response's own Date, so no clock is needed).
        var wait = after?.Delta ?? (after?.Date is { } when ? when - (response.Headers.Date ?? when) : null);
        wait ??= TimeSpan.FromSeconds(2 * Math.Pow(2, attempt - 1));
        if (wait < TimeSpan.Zero)
            wait = TimeSpan.Zero;
        return wait > TimeSpan.FromMinutes(2) ? null : wait;
    }

    private HttpRequestMessage Request(HttpMethod method, string path, HttpContent? content)
    {
        var request = new HttpRequestMessage(method, setup.Endpoint(path)) { Content = content };
        var key = (options.Value.Cloud.ApiKey ?? "").Trim();
        if (setup.Api == CloudApi.Anthropic)
        {
            request.Headers.Add("x-api-key", key);
            request.Headers.Add("anthropic-version", AnthropicVersion);
            if (content is not null)
                request.Headers.Add("anthropic-beta", "server-side-fallback-2026-07-01");
        }
        else
        {
            request.Headers.Authorization = new("Bearer", key);
        }
        return request;
    }

    private string Said(HttpStatusCode code) =>
        (int)code switch
        {
            401 or 403 => string.Create(CultureInfo.InvariantCulture, $"{setup.Name} refused the API key ({(int)code})."),
            404 => $"{setup.Name} doesn't know that model or address (404).",
            429 => $"{setup.Name} is limiting requests (429): too many, or a spending limit.",
            _ => string.Create(CultureInfo.InvariantCulture, $"{setup.Name} answered {(int)code}."),
        };
}
