using System.Collections.Concurrent;
using System.Net;
using System.Text;
using System.Text.Json.Nodes;

namespace Ollo.Tests.Fakes;

/// <summary>
/// Stands in for a cloud provider: Anthropic's Messages API (<c>/v1/messages</c>, <c>x-api-key</c>) or an
/// OpenAI-compatible one (<c>/v1/chat/completions</c>, a bearer token). Each answer comes from an inner
/// <see cref="FakeModel"/>, as if it were the provider's model; every request is recorded (its URL, the key it carried
/// and its body), so a test can tell what reached the cloud and what didn't.
/// </summary>
public sealed class FakeCloud : HttpMessageHandler
{
    private readonly HttpMessageInvoker _inner;

    public FakeCloud(bool anthropic)
    {
        Anthropic = anthropic;
        Model = new FakeModel { AnswersChatDecisions = true };
        _inner = new HttpMessageInvoker(Model);
    }

    public bool Anthropic { get; }

    /// <summary>The model behind the API: its Prompts, Systems and ChatDecisions are what the cloud was asked.</summary>
    public FakeModel Model { get; }

    /// <summary>Answers every request with this status first, this many times (say, 429 with Retry-After).</summary>
    public (HttpStatusCode Status, int Times, TimeSpan? RetryAfter)? Fail { get; set; }

    /// <summary>The key the provider expects; any other is a 401.</summary>
    public string Key { get; set; } = "";

    public ConcurrentQueue<(Uri Url, string? Key, string Body)> Requests { get; } = new();

    /// <summary>The requests that asked something (not the model list the health check reads).</summary>
    public IReadOnlyList<(Uri Url, string? Key, string Body)> Asked => Requests.Where(r => !r.Url.AbsolutePath.EndsWith("/models", StringComparison.Ordinal)).ToList();

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var body = request.Content is null ? "" : await request.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        var key = Anthropic
            ? request.Headers.TryGetValues("x-api-key", out var values) ? values.FirstOrDefault() : null
            : request.Headers.Authorization?.Parameter;
        var url = request.RequestUri ?? throw new InvalidOperationException("No URL.");
        Requests.Enqueue((url, key, body));
        if (!string.Equals(key, Key, StringComparison.Ordinal))
            return new HttpResponseMessage(HttpStatusCode.Unauthorized);
        if (Fail is { Times: > 0 } fail)
        {
            Fail = fail with { Times = fail.Times - 1 };
            var failed = new HttpResponseMessage(fail.Status);
            if (fail.RetryAfter is { } after)
                failed.Headers.RetryAfter = new System.Net.Http.Headers.RetryConditionHeaderValue(after);
            return failed;
        }
        var path = url.AbsolutePath;
        if (path.EndsWith("/models", StringComparison.Ordinal))
            return Json(new JsonObject { ["data"] = new JsonArray(new JsonObject { ["id"] = "cloud-model" }) });
        if (path.EndsWith("/embeddings", StringComparison.Ordinal))
            return await Forward(url, body, cancellationToken).ConfigureAwait(false);
        if (!Anthropic)
            return await Forward(url, body, cancellationToken).ConfigureAwait(false);
        return await Messages(url, body, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>The Messages API, answered by the inner model asked in the chat form, and turned back into Anthropic's.</summary>
    private async Task<HttpResponseMessage> Messages(Uri url, string body, CancellationToken ct)
    {
        var asked = JsonNode.Parse(body)?.AsObject() ?? [];
        var chat = new JsonObject
        {
            ["model"] = asked["model"]?.DeepClone(),
            ["messages"] = new JsonArray(
                new JsonObject { ["role"] = "system", ["content"] = asked["system"]?.DeepClone() },
                new JsonObject { ["role"] = "user", ["content"] = asked["messages"]?[0]?["content"]?.DeepClone() }
            ),
            ["response_format"] = new JsonObject
            {
                ["type"] = "json_schema",
                ["json_schema"] = new JsonObject { ["name"] = "answer", ["schema"] = asked["output_config"]?["format"]?["schema"]?.DeepClone() },
            },
        };
        using var answered = await Forward(new Uri(url, "/v1/chat/completions"), chat.ToJsonString(), ct).ConfigureAwait(false);
        var answer = JsonNode.Parse(await answered.Content.ReadAsStringAsync(ct).ConfigureAwait(false));
        var text = answer?["choices"]?[0]?["message"]?["reasoning_content"]?.GetValue<string>() ?? "";
        return Json(new JsonObject
        {
            ["type"] = "message",
            ["role"] = "assistant",
            ["stop_reason"] = "end_turn",
            ["content"] = new JsonArray(new JsonObject { ["type"] = "text", ["text"] = text }),
        });
    }

    /// <summary>Asks the inner model; its chat answer has the text in <c>reasoning_content</c>, which Ollo reads too.</summary>
    private async Task<HttpResponseMessage> Forward(Uri url, string body, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, url) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
        return await _inner.SendAsync(request, ct).ConfigureAwait(false);
    }

    private static HttpResponseMessage Json(JsonObject body) =>
        new(HttpStatusCode.OK) { Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json") };

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _inner.Dispose();
            Model.Dispose();
        }
        base.Dispose(disposing);
    }
}
