using System.Net;
using System.Text.Json.Nodes;
using Ollo.Audio;
using Ollo.Auth;
using Ollo.Cloud;

namespace Ollo.Tests.UnitTests;

/// <summary>The cloud model's configuration, its route rules, the strict schemas it is sent, and its retries.</summary>
[TestFixture]
public class CloudTests
{
    private static OlloOptions With(string provider, string consent = "2026-12-02", string? key = "k", string url = "", string model = "", string embedding = "") =>
        new() { EmbeddingModel = embedding, Cloud = new CloudOptions { Provider = provider, Consent = consent, ApiKey = key, Url = url, Model = model } };

    [Test]
    public void ByDefault_ThereIsNoCloudModel()
    {
        var setup = CloudSetup.From(new OlloOptions());

        Assert.That(setup.On, Is.False);
        Assert.That(setup.Problem, Is.Null);
    }

    [TestCase("anthropic", "", "k", "", "", "agreed", TestName = "A provider without consent stops startup")]
    [TestCase("anthropic", "2026-12-02", null, "", "", "API key", TestName = "A provider without a key stops startup")]
    [TestCase("gemini", "2026-12-02", "k", "", "", "anthropic, openai or custom", TestName = "An unknown provider stops startup")]
    [TestCase("custom", "2026-12-02", "k", "http://llm.example.com/v1", "m", "https://", TestName = "A custom provider over plain HTTP stops startup")]
    [TestCase("custom", "2026-12-02", "k", "https://user:pw@llm.example.com/v1", "m", "https://", TestName = "A custom address with a password stops startup")]
    [TestCase("custom", "2026-12-02", "k", "https://llm.example.com/v1", "", "Ollo:Cloud:Model", TestName = "A custom provider without a model stops startup")]
    public void ABadSetup_IsRefused(string provider, string consent, string? key, string url, string model, string why)
    {
        var setup = CloudSetup.From(With(provider, consent, key, url, model));

        Assert.That(setup.On, Is.False);
        Assert.That(setup.Problem, Does.Contain(why));
    }

    [Test]
    public void Anthropic_UsesItsMessagesApi_WithOpusForNotes_HaikuForQuestions_AndNoEmbeddings()
    {
        var setup = CloudSetup.From(With("Anthropic", url: "https://elsewhere.example"));

        Assert.That(setup.On, Is.True);
        Assert.That(setup.Host, Is.EqualTo("api.anthropic.com"), "the preset's host, whatever Url says");
        Assert.That(setup.Endpoint("messages").AbsoluteUri, Is.EqualTo("https://api.anthropic.com/v1/messages"));
        Assert.That(setup.Api, Is.EqualTo(CloudApi.Anthropic));
        Assert.That((setup.Model, setup.DecisionModel, setup.EmbeddingModel), Is.EqualTo(("claude-opus-5-5", "claude-haiku-5-5", (string?)null)));
        Assert.That(setup.Name, Is.EqualTo("Claude"));
    }

    [Test]
    public void OpenAI_HasEmbeddings_UnlessALocalEmbeddingModelIsSet()
    {
        Assert.That(CloudSetup.From(With("openai")).EmbeddingModel, Is.EqualTo("text-embedding-3-small"));
        Assert.That(CloudSetup.From(With("openai", embedding: "qwen3-embedding-0.6b")).EmbeddingModel, Is.Null, "the local one is used for every meeting");
        Assert.That((CloudSetup.From(With("openai")).Model, CloudSetup.From(With("openai")).DecisionModel), Is.EqualTo(("gpt-6.2-sol", "gpt-6-luna")));
    }

    [Test]
    public void ACustomProvider_IsTheOneHostEntered()
    {
        var setup = CloudSetup.From(With("custom", url: "https://LLM.example.com:8443/v1/", model: "llama-4"));

        Assert.That((setup.Host, setup.Port, setup.Api, setup.Model, setup.DecisionModel), Is.EqualTo(("llm.example.com", 8443, CloudApi.Compatible, "llama-4", "llama-4")));
        Assert.That(setup.Endpoint("chat/completions").AbsoluteUri, Is.EqualTo("https://llm.example.com:8443/v1/chat/completions"));
    }

    [Test]
    public void TheRoute_IsLocalUnlessSaidOtherwise_AndLocalCannotBeWidened()
    {
        var on = new ModelPlace(CloudSetup.From(With("anthropic")));
        Assert.That(on.Route, Is.EqualTo(ModelRoute.Local), "unset is local");
        Assert.That(on.For(keepLocal: false), Is.EqualTo(ModelRoute.Cloud));
        Assert.That(on.For(keepLocal: true), Is.EqualTo(ModelRoute.Local));
        Assert.That(on.For(keepLocal: false), Is.EqualTo(ModelRoute.Local), "once local, the scope stays local");

        var around = new ModelPlace(CloudSetup.From(With("anthropic")));
        using (RouteScope.Use(ModelRoute.Local))
        using (RouteScope.Use(ModelRoute.Cloud))
            Assert.That(around.Route, Is.EqualTo(ModelRoute.Local), "a cloud route inside a local one is local");
        using (RouteScope.Use(ModelRoute.Cloud))
            Assert.That(around.Route, Is.EqualTo(ModelRoute.Cloud));
        Assert.That(around.Route, Is.EqualTo(ModelRoute.Local));

        var off = new ModelPlace(CloudSetup.Off);
        using (RouteScope.Use(ModelRoute.Cloud))
            Assert.That(off.For(keepLocal: false), Is.EqualTo(ModelRoute.Local), "no cloud model, nothing goes to one");
    }

    [Test]
    public void TheSchema_IsMadeStrict_AsTheCloudApisRequire()
    {
        var schema = JsonNode.Parse("""
            { "type": "object", "properties": {
                "a": { "type": "integer", "minimum": 0, "maximum": 5 },
                "b": { "type": "array", "items": { "type": "object", "properties": { "c": { "type": "string", "maxLength": 9 } } } } },
              "required": ["a"] }
            """)?.AsObject() ?? throw new AssertionException("no schema");

        var strict = CloudSchema.Strict(schema);

        Assert.That(strict["additionalProperties"]?.GetValue<bool>(), Is.False);
        Assert.That(strict["required"]?.AsArray().Select(n => n?.GetValue<string>()), Is.EqualTo(new[] { "a", "b" }));
        Assert.That(strict["properties"]?["a"]?.AsObject().ContainsKey("minimum"), Is.False);
        var item = strict["properties"]?["b"]?["items"];
        Assert.That(item?["additionalProperties"]?.GetValue<bool>(), Is.False);
        Assert.That(item?["properties"]?["c"]?.AsObject().ContainsKey("maxLength"), Is.False);
        Assert.That(schema.ContainsKey("additionalProperties"), Is.False, "the original is left as it was");
    }

    [TestCase(429, 1, 3, 3.0, TestName = "A 429 is retried after its Retry-After")]
    [TestCase(529, 1, null, 2.0, TestName = "Anthropic's 529 overloaded is retried after a short backoff")]
    [TestCase(503, 2, null, 4.0, TestName = "A 503 is retried, backing off")]
    [TestCase(429, 1, 600, null, TestName = "A wait of ten minutes (a spending limit) is not waited for")]
    [TestCase(429, 4, 1, null, TestName = "After four tries it gives up")]
    [TestCase(400, 1, null, null, TestName = "A bad request is not retried")]
    [TestCase(401, 1, null, null, TestName = "A refused key is not retried")]
    public void Retries_FollowTheProvider(int status, int attempt, int? retryAfter, double? seconds)
    {
        using var response = new HttpResponseMessage((HttpStatusCode)status);
        if (retryAfter is { } after)
            response.Headers.RetryAfter = new System.Net.Http.Headers.RetryConditionHeaderValue(TimeSpan.FromSeconds(after));

        var wait = CloudModel.Retry(response, attempt);

        Assert.That(wait?.TotalSeconds, Is.EqualTo(seconds));
    }

    [Test]
    public void TheMacApp_HandsTheCloudKeyOverStdin_AsOlloCloudApiKey()
    {
        var keys = KeysFromStdin.Read(new StringReader("User=u\nCloud=sk-test\n\n"));

        Assert.That(keys["Ollo:Cloud:ApiKey"], Is.EqualTo("sk-test"));
        Assert.That(keys["Ollo:Keys:User"], Is.EqualTo("u"));
    }
}
