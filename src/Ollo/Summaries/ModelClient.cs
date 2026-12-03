using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using Ollo.Audio;
using Ollo.Cloud;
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
/// <para>With the opt-in cloud model on, a request whose scope routes to the cloud (<see cref="ModelPlace"/>: a meeting outside
/// a Keep-local project) goes to <see cref="CloudModel"/> instead; any other goes to the local model server, as before.</para>
/// </remarks>
public sealed class ModelClient(
    HttpClient http,
    IOptions<OlloOptions> options,
    ModelLoading loading,
    TimeProvider clock,
    ILogger<ModelClient> log,
    CloudModel? cloud = null,
    ModelPlace? place = null
)
{
    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web)
    {
        RespectNullableAnnotations = false,
        RespectRequiredConstructorParameters = false,
    };

    /// <summary>The chat model this scope's requests go to: the cloud's when it routes there, else the local server's.</summary>
    public string Model => Routed?.ModelFor(CloudRole.Chat) ?? options.Value.Model;

    /// <summary>The local model server's chat model, whatever the route (the health train's link is about it).</summary>
    public string LocalModel => options.Value.Model;

    /// <summary>This scope's requests go to the cloud model.</summary>
    public bool UsesCloud => Routed is not null;

    /// <summary>The cloud model when this scope routes to it, else null.</summary>
    private CloudModel? Routed => place?.UsesCloud == true ? cloud : null;

    /// <summary><c>cloud</c> or <c>local</c>: where this scope's requests go, as a summary records it.</summary>
    public string Where => UsesCloud ? "cloud" : "local";

    /// <summary>The cloud provider's name (Claude, OpenAI, a host) when this scope uses it, else null.</summary>
    public string? Provider => Routed?.Setup.Name;

    /// <summary>
    /// The embedding model the search index is made with: the local one when it is set (for every meeting, so all
    /// indexes compare), else the cloud provider's, else none.
    /// </summary>
    public string? EmbeddingModel =>
        !string.IsNullOrWhiteSpace(options.Value.EmbeddingModel) ? options.Value.EmbeddingModel : cloud?.Setup.EmbeddingModel;

    /// <summary>The cloud provider's embedding model, when it is the one indexes are made with (no local one is set).</summary>
    public string? CloudEmbeddingModel => string.IsNullOrWhiteSpace(options.Value.EmbeddingModel) ? cloud?.Setup.EmbeddingModel : null;

    /// <summary>
    /// Whether this scope may make vectors: with a local embedding model always; with only the cloud's, only for a
    /// scope that routes to the cloud (a Keep-local meeting is then found by its words).
    /// </summary>
    public bool CanEmbed => !string.IsNullOrWhiteSpace(options.Value.EmbeddingModel) || Routed?.Setup.EmbeddingModel is not null;

    /// <summary>
    /// The handler every model call goes through: to an address on this Mac or your own network only
    /// (<see cref="PrivateConnections"/>), or, with <see cref="OlloOptions.ModelSocket"/>, every connection to that Unix
    /// socket.
    /// </summary>
    public static HttpMessageHandler Handler(OlloOptions o) => Handler(o, PrivateConnections.System);

    /// <inheritdoc cref="Handler(OlloOptions)"/>
    public static HttpMessageHandler Handler(OlloOptions o, PrivateConnections connections)
    {
        var handler = new SocketsHttpHandler { PooledConnectionLifetime = TimeSpan.FromMinutes(5) };
        if (string.IsNullOrEmpty(o.ModelSocket))
        {
            handler.ConnectCallback = connections.Connect;
            return handler;
        }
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

    private HttpRequestMessage Request(HttpMethod method, string path, HttpContent? content = null) => Request(method, Url(path), content);

    /// <summary>A request with <see cref="OlloOptions.ModelApiKey"/>, when one is set, as every call to the server carries.</summary>
    private HttpRequestMessage Request(HttpMethod method, Uri url, HttpContent? content)
    {
        var request = new HttpRequestMessage(method, url) { Content = content };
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
    /// <remarks>
    /// Counted as asking from before the model is loaded until the answer is in, so the model is never unloaded while
    /// it answers.
    /// </remarks>
    public Task<T> Ask<T>(string system, string user, JsonObject schema, int maxTokens, CancellationToken ct) =>
        Ask<T>(system, user, schema, maxTokens, think: true, ct);

    /// <inheritdoc cref="Ask{T}(string, string, JsonObject, int, CancellationToken)"/>
    /// <param name="think">
    /// False: a reasoning model is asked not to think first (<c>reasoning_effort: none</c>, which LM Studio honours for
    /// Qwen). With a schema, LM Studio's grammar holds from the first token, so a model left thinking writes its answer
    /// as its first thought, in the thinking block, without having thought: for the typed questions, worse than not
    /// thinking (docs/development.md, the decision-model evaluation). A server or model without reasoning ignores it.
    /// </param>
    public async Task<T> Ask<T>(string system, string user, JsonObject schema, int maxTokens, bool think, CancellationToken ct)
    {
        if (Routed is { } routed)
            return await routed.Ask<T>(CloudRole.Chat, system, user, schema, maxTokens, ct).ConfigureAwait(false);
        return await AskLocal<T>(system, user, schema, maxTokens, think, ct).ConfigureAwait(false);
    }

    private async Task<T> AskLocal<T>(string system, string user, JsonObject schema, int maxTokens, bool think, CancellationToken ct)
    {
        loading.Began();
        loading.LastUsed = clock.GetUtcNow();
        try
        {
            await EnsureLoaded(ct).ConfigureAwait(false);
            return await Complete<T>(Model, system, user, schema, maxTokens, think, ct).ConfigureAwait(false);
        }
        finally
        {
            loading.LastUsed = clock.GetUtcNow();
            loading.Ended();
        }
    }

    /// <summary>
    /// <see cref="Ask{T}"/> of another model on the same server (<see cref="OlloOptions.DecisionChatModel"/>): never
    /// loaded or unloaded here, and not counted as using the chat model, which may be unloaded meanwhile.
    /// </summary>
    public Task<T> AskOther<T>(string model, string system, string user, JsonObject schema, int maxTokens, bool think, CancellationToken ct) =>
        Complete<T>(model, system, user, schema, maxTokens, think, ct);

    private async Task<T> Complete<T>(string model, string system, string user, JsonObject schema, int maxTokens, bool think, CancellationToken ct)
    {
        var body = new JsonObject
        {
            ["model"] = model,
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
        if (!think)
            body["reasoning_effort"] = "none";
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
        if (string.IsNullOrWhiteSpace(options.Value.EmbeddingModel))
            return Routed is { } routed ? await routed.Embed(texts, ct).ConfigureAwait(false) : null;
        if (texts.Count == 0)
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

    // ---- Loading the model only while it's needed (ModelOnDemand; LM Studio's own API beside /v1) ----

    private string Root => options.Value.ModelUrl.TrimEnd('/') is var u && u.EndsWith("/v1", StringComparison.Ordinal) ? u[..^3] : options.Value.ModelUrl.TrimEnd('/');

    private HttpRequestMessage Studio(HttpMethod method, string path, JsonObject? body = null) =>
        Request(method, new Uri(Root + "/api/v1/" + path), body is null ? null : JsonContent.Create(body));

    /// <summary>LM Studio's entry for the model (its key may carry the publisher: "qwen/" + Model), or null.</summary>
    private async Task<JsonObject?> Entry(CancellationToken ct)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(5));
        try
        {
            using var request = Studio(HttpMethod.Get, "models");
            using var response = await http.SendAsync(request, timeout.Token).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                log.LogWarning("LM Studio answered {Status} when asked for its models", (int)response.StatusCode);
                return null;
            }
            var all = await response.Content.ReadFromJsonAsync<JsonObject>(timeout.Token).ConfigureAwait(false);
            return (all?["models"] as JsonArray)?.OfType<JsonObject>().FirstOrDefault(m =>
                m["key"]?.GetValue<string>() is { } key && (string.Equals(key, Model, StringComparison.Ordinal) || key.EndsWith("/" + Model, StringComparison.Ordinal)));
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or JsonException or InvalidOperationException)
        {
            return null;
        }
    }

    private static string? LoadedInstance(JsonObject entry) => LoadedInstances(entry).FirstOrDefault();

    private static IEnumerable<string> LoadedInstances(JsonObject entry) =>
        (entry["loaded_instances"] as JsonArray)?.OfType<JsonObject>().Select(i => i["id"]?.GetValue<string>()).OfType<string>() ?? [];

    /// <summary>With ModelOnDemand: whether the model is downloaded, loaded or not (it is loaded when needed).</summary>
    public async Task<bool> Downloaded(CancellationToken ct) => options.Value.ModelOnDemand && await Entry(ct).ConfigureAwait(false) is not null;

    /// <summary>With ModelOnDemand: loads the model, with ModelContext tokens of room, unless it is loaded already.</summary>
    public async Task EnsureLoaded(CancellationToken ct)
    {
        if (!options.Value.ModelOnDemand)
            return;
        await loading.Lock.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            if (await Entry(ct).ConfigureAwait(false) is not { } entry || LoadedInstance(entry) is not null || entry["key"]?.GetValue<string>() is not { } key)
                return;
            var body = new JsonObject { ["model"] = key, ["context_length"] = options.Value.ModelContext };
            using var request = Studio(HttpMethod.Post, "models/load", body);
            using var response = await http.SendAsync(request, ct).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                var said = await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
                throw new HttpRequestException(string.Create(CultureInfo.InvariantCulture, $"LM Studio didn't load {Model} ({(int)response.StatusCode}): {said}"));
            }
            loading.Ours = await Entry(ct).ConfigureAwait(false) is { } loaded ? LoadedInstance(loaded) : null;
            loading.LastUsed = clock.GetUtcNow();
        }
        finally
        {
            loading.Lock.Release();
        }
    }

    /// <summary>
    /// With ModelOnDemand: unloads the model the app loaded, once nothing has used it for ModelIdleMinutes and no
    /// question is being asked of it. Checked again once the loading lock is held, since a question may have begun.
    /// </summary>
    public async Task<bool> UnloadIfIdle(CancellationToken ct)
    {
        if (!Idle())
            return false;
        await loading.Lock.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            if (!Idle() || loading.Ours is not { } ours)
                return false;
            using var request = Studio(HttpMethod.Post, "models/unload", new JsonObject { ["instance_id"] = ours });
            using var response = await http.SendAsync(request, ct).ConfigureAwait(false);
            if (response.IsSuccessStatusCode)
            {
                loading.Ours = null;
                return true;
            }
            log.LogWarning("LM Studio answered {Status} when asked to unload {Model}", (int)response.StatusCode, Model);
            // Gone already (you unloaded it in LM Studio) counts too: it isn't ours to unload any more.
            if (await Entry(ct).ConfigureAwait(false) is { } entry && !LoadedInstances(entry).Contains(ours, StringComparer.Ordinal))
                loading.Ours = null;
            return false;
        }
        catch (HttpRequestException e)
        {
            log.LogWarning(e, "LM Studio could not be asked to unload {Model}", Model);
            return false;
        }
        finally
        {
            loading.Lock.Release();
        }
    }

    private bool Idle() =>
        options.Value.ModelOnDemand
        && loading.Ours is not null
        && loading.Asking == 0
        && clock.GetUtcNow() - loading.LastUsed >= TimeSpan.FromMinutes(options.Value.ModelIdleMinutes);
}
