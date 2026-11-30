using System.Collections.Concurrent;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Ollo.Tests.Fakes;

/// <summary>
/// Stands in for LM Studio: lists the model while <see cref="Up"/>, and answers each chat completion with notes in
/// <c>reasoning_content</c> (where the real one puts a structured answer), or with <see cref="Answer"/> when set.
/// </summary>
public sealed class FakeModel : HttpMessageHandler
{
    public bool Up { get; set; } = true;

    /// <summary>Replaces the notes the model answers with (say, something that is not JSON).</summary>
    public string? Answer { get; set; }

    public ConcurrentQueue<string> Prompts { get; } = new();

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        if (!Up)
            return new HttpResponseMessage(HttpStatusCode.ServiceUnavailable);
        var path = request.RequestUri?.AbsolutePath ?? "";
        if (path.EndsWith("/models", StringComparison.Ordinal))
            return Json(new JsonObject { ["data"] = new JsonArray(new JsonObject { ["id"] = "qwen3.6-35b-a3b" }) });

        var body = JsonNode.Parse(await (request.Content?.ReadAsStringAsync(cancellationToken) ?? Task.FromResult("{}")).ConfigureAwait(false));
        var user = body?["messages"]?[1]?["content"]?.GetValue<string>() ?? "";
        Prompts.Enqueue(user);
        var notes = Answer ?? JsonSerializer.Serialize(new
        {
            gist = $"Notes {Prompts.Count}",
            summary = "They talked.",
            decisions = new[] { "Ship it" },
            actionItems = new[] { new { owner = "You", task = "Send the notes" } },
            questions = Array.Empty<string>(),
            tags = new[] { "Budget", "q3 roadmap" },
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

    private static HttpResponseMessage Json(JsonObject body) =>
        new(HttpStatusCode.OK) { Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json") };
}
