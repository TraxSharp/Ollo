using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using Ollo.Audio;
using Microsoft.Extensions.Options;

namespace Ollo.Summaries;

/// <summary>
/// An OpenAI-compatible model server (LM Studio or Ollama on the Mac, or llama-server on a server): whether the model is
/// listed, and one structured answer. Used only by the health
/// train and the Summarize train, inside the moves they make on the ModelLink and Meeting machines.
/// </summary>
/// <remarks>
/// LM Studio returns a grammar-constrained answer from this Qwen model in <c>reasoning_content</c>, with <c>content</c>
/// empty (seen 2026-11-29, with and without <c>/no_think</c>), so the answer is whichever of the two is filled.
/// </remarks>
public sealed class ModelClient(HttpClient http, IOptions<OlloOptions> options)
{
    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web)
    {
        RespectNullableAnnotations = false,
        RespectRequiredConstructorParameters = false,
    };

    public string Model => options.Value.Model;

    /// <summary>The handler for <see cref="OlloOptions.ModelSocket"/>: every connection goes to that Unix socket.</summary>
    public static HttpMessageHandler Handler(OlloOptions o)
    {
        var handler = new SocketsHttpHandler { PooledConnectionLifetime = TimeSpan.FromMinutes(5) };
        if (string.IsNullOrEmpty(o.ModelSocket))
            return handler;
        var path = o.ModelSocket;
        handler.UseProxy = false;
        handler.ConnectCallback = async (_, ct) =>
        {
            var socket = new System.Net.Sockets.Socket(System.Net.Sockets.AddressFamily.Unix, System.Net.Sockets.SocketType.Stream, System.Net.Sockets.ProtocolType.Unspecified);
            try
            {
                await socket.ConnectAsync(new System.Net.Sockets.UnixDomainSocketEndPoint(path), ct).ConfigureAwait(false);
                return new System.Net.Sockets.NetworkStream(socket, ownsSocket: true);
            }
            catch
            {
                socket.Dispose();
                throw;
            }
        };
        return handler;
    }

    private HttpRequestMessage Request(HttpMethod method, string path, HttpContent? content = null)
    {
        var request = new HttpRequestMessage(method, Url(path)) { Content = content };
        if (!string.IsNullOrEmpty(options.Value.ModelApiKey))
            request.Headers.Authorization = new("Bearer", options.Value.ModelApiKey.Trim());
        return request;
    }

    /// <summary>True when the model server answers within five seconds and lists the model.</summary>
    public async Task<bool> HasModel(CancellationToken ct) => (await Listed(ct).ConfigureAwait(false)).ContainsKey(Model);

    /// <summary>
    /// Every model the server lists, with its status when it gives one (a llama-server router says loaded, unloaded or
    /// sleeping); empty when it does not answer within five seconds.
    /// </summary>
    public async Task<IReadOnlyDictionary<string, string?>> Listed(CancellationToken ct)
    {
        var none = new Dictionary<string, string?>(StringComparer.Ordinal);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(5));
        try
        {
            using var request = Request(HttpMethod.Get, "models");
            using var response = await http.SendAsync(request, timeout.Token).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
                return none;
            var models = await response.Content.ReadFromJsonAsync<JsonObject>(timeout.Token).ConfigureAwait(false);
            if (models?["data"] is not JsonArray data)
                return none;
            foreach (var m in data.OfType<JsonObject>())
                if (m["id"] is JsonValue id && id.TryGetValue<string>(out var name))
                    none[name] = m["status"]?["value"] is JsonValue v && v.TryGetValue<string>(out var status) ? status : null;
            return none;
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or JsonException or InvalidOperationException)
        {
            return none;
        }
    }

    /// <summary>One chat completion constrained to <paramref name="schema"/>, read as <typeparamref name="T"/>.</summary>
    public async Task<T> Ask<T>(string system, string user, JsonObject schema, int maxTokens, CancellationToken ct)
    {
        var body = new JsonObject
        {
            ["model"] = Model,
            ["temperature"] = 0.2,
            ["max_tokens"] = maxTokens,
            ["messages"] = new JsonArray(
                new JsonObject { ["role"] = "system", ["content"] = system },
                new JsonObject { ["role"] = "user", ["content"] = user }
            ),
            ["response_format"] = new JsonObject
            {
                ["type"] = "json_schema",
                ["json_schema"] = new JsonObject { ["name"] = "notes", ["strict"] = true, ["schema"] = schema.DeepClone() },
            },
        };
        using var request = Request(HttpMethod.Post, "chat/completions", JsonContent.Create(body));
        using var response = await http.SendAsync(request, ct).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        var answer = await response.Content.ReadFromJsonAsync<JsonObject>(ct).ConfigureAwait(false);
        var message = answer?["choices"]?[0]?["message"];
        var finish = answer?["choices"]?[0]?["finish_reason"]?.GetValue<string>();
        var text = new[] { message?["content"], message?["reasoning_content"] }
            .Select(n => n?.GetValue<string>())
            .FirstOrDefault(t => !string.IsNullOrWhiteSpace(t));
        if (text is null)
            throw new InvalidDataException("The model answered with nothing.");
        if (string.Equals(finish, "length", StringComparison.Ordinal))
            throw new InvalidDataException("The model's answer was cut off at its length limit.");
        return JsonSerializer.Deserialize<T>(text, Web)
            ?? throw new InvalidDataException("The model's answer was not the notes it was asked for.");
    }

    /// <summary>
    /// One vector per text from <see cref="OlloOptions.EmbeddingModel"/>, each scaled to length 1, in order. Null when
    /// no embedding model is configured.
    /// </summary>
    public async Task<float[][]?> Embed(IReadOnlyList<string> texts, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(options.Value.EmbeddingModel) || texts.Count == 0)
            return string.IsNullOrWhiteSpace(options.Value.EmbeddingModel) ? null : [];
        var body = new JsonObject
        {
            ["model"] = options.Value.EmbeddingModel,
            ["input"] = new JsonArray([.. texts.Select(t => (JsonNode)t)]),
        };
        using var request = Request(HttpMethod.Post, "embeddings", JsonContent.Create(body));
        using var response = await http.SendAsync(request, ct).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        var answer = await response.Content.ReadFromJsonAsync<JsonObject>(ct).ConfigureAwait(false);
        if (answer?["data"] is not JsonArray data || data.Count != texts.Count)
            throw new InvalidDataException("The embedding model answered with the wrong number of vectors.");
        return data
            .OrderBy(d => d?["index"]?.GetValue<int>() ?? 0)
            .Select(d => Index.Vectors.Unit(d?["embedding"]?.AsArray().Select(v => v?.GetValue<float>() ?? 0F).ToArray() ?? []))
            .ToArray();
    }

    private Uri Url(string path) => new($"{options.Value.ModelUrl.TrimEnd('/')}/{path}");
}
