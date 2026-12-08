using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Ollo.Context;
using Ollo.Tests.ContextServers.Contract;
using Trax.Api.Auth;
using Trax.Api.Auth.ApiKey;
using Trax.Api.Extensions;
using Trax.Api.GraphQL.Extensions;
using Trax.Core.Extensions;
using Trax.Effect.Data.InMemory.Extensions;
using Trax.Effect.Extensions;
using Trax.Mediator.Extensions;

namespace Ollo.Tests.ContextServers;

/// <summary>
/// A context server that speaks the protocol, keeps what it was asked, and refuses as told: version 1 (REST under
/// <c>/ollo/v1</c>, docs/context-servers.md), or version 2 (<see cref="Version"/> 2), where <c>/ollo/graphql</c> is
/// answered by a Trax host serving docs/ollo-context.graphql, unchanged, through <c>AddContractSchema</c> and the trains
/// <c>trax generate --contract</c> wrote from it (<see cref="Contract"/>). Both answer from the same data, so the same
/// tests run over either. Sign-in (<c>/ollo/v1/device</c>, <c>/token</c>, <c>/revoke</c>) and live sessions stay on
/// version 1 for both, as the protocol says.
/// </summary>
public sealed class FakeServer(int version = 1) : HttpMessageHandler
{
    public const string OneThing = """
        { "id": "q-1", "asker": "design review", "text": "Where should the zip code live?",
          "options": [ { "label": "Session", "description": "Lost when the tab closes", "recommended": true }, { "label": "Cookie", "description": null, "recommended": false } ],
          "parts": [] }
        """;

    public const string Parts = """
        { "id": "q-2", "asker": "design review", "text": null, "options": [],
          "parts": [
            { "text": "Where should it live?", "header": "Storage", "multiSelect": false, "options": [ { "label": "Session", "recommended": true }, { "label": "Cookie" } ] },
            { "text": "Which pages need it?", "multiSelect": true, "options": [ { "label": "Sign-up" }, { "label": "Profile" } ] } ] }
        """;

    public const string Me = """{ "login": "kim", "name": "Kim Lee" }""";

    public const string Repositories = """{ "repositories": [ { "owner": "acme", "repo": "Widgets", "spoken": ["widgets app"] }, { "owner": "acme", "repo": "Gadgets" } ] }""";

    public const string Brief = """
        { "items": [
            { "kind": "review", "owner": "acme", "repo": "Widgets", "number": 238, "title": "Review the zip code fix", "why": "kim asked you", "url": "https://tracker.example.org/238", "at": "2026-12-02T09:00:00Z" },
            { "kind": "standup", "owner": "acme", "repo": "Gadgets", "number": null, "title": "Plan the next release", "why": "a kind Ollo doesn't have", "url": null, "at": "2026-12-01T09:00:00Z" },
            { "kind": "review", "owner": "elsewhere", "repo": "Thing", "number": 5, "title": "Not asked for", "why": "x", "url": null, "at": null } ],
          "errors": [] }
        """;

    public const string Offers = """
        { "offers": [
            { "kind": "action", "how": "new-item", "name": "New item", "target": "repository", "titled": true, "quotes": true, "maxLength": 8000 },
            { "kind": "decision", "how": "note-on-item", "name": "Decision on the issue", "target": "ref", "titled": false, "quotes": false, "maxLength": 400 } ] }
        """;

    public const string Filed = """{ "url": "https://tracker.example.org/items/41", "title": "Zip code" }""";

    /// <summary>The one item it knows.</summary>
    public static readonly ContextRef Known = new("acme", "Widgets", 230);

    private readonly SemaphoreSlim _starting = new(1, 1);
    private int _tokens;
    private int _refreshes;
    private WebApplication? _graphql;
    private HttpMessageInvoker? _toGraphql;

    /// <summary>1: REST only; 2: GraphQL for everything but sign-in and live sessions.</summary>
    public int Version => version;

    public IList<Ask> Asked { get; } = new List<Ask>();

    /// <summary>What the device grant's polls answer, in turn, before it is allowed.</summary>
    public Queue<string> Polls { get; } = new();

    public string[] Features { get; init; } = ["questions", "filing", "brief"];

    public string Question { get; init; } = OneThing;

    public ISet<string> Refused { get; } = new HashSet<string>(StringComparer.Ordinal);

    public bool RefuseAll { get; set; }

    public bool RefreshRefused { get; set; }

    public bool RevokeFails { get; init; }

    public bool StaleAnswers { get; init; }

    /// <summary>How many times it filed work (a repeated idempotency key files nothing again).</summary>
    public int Filings { get; private set; }

    public TimeProvider Clock { get; set; } = TimeProvider.System;

    /// <summary>The item, as its JSON says it.</summary>
    public string Item => $$"""
        { "kind": "issue", "title": "Keep the zip code between steps", "state": "Review", "url": "https://tracker.example.org/230",
          "notes": [ { "label": "Decided", "text": "Keep it in the session", "url": null }, { "label": "Linked", "text": "acme/Widgets#238", "url": "https://tracker.example.org/238" } ],
          "question": {{Question}} }
        """;

    /// <summary>Whether a request with <paramref name="bearer"/> is refused as unsigned.</summary>
    public bool Refuses(string? bearer) => bearer is null || RefuseAll || Refused.Contains(bearer);

    /// <summary>Files once more; answers what filing answers.</summary>
    public string File()
    {
        lock (Asked)
            Filings++;
        return Filed;
    }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var text = request.Content is null ? "" : await request.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        var body = text.Length == 0 ? null : JsonNode.Parse(text);
        var path = request.RequestUri?.PathAndQuery ?? "";
        var bearer = request.Headers.Authorization?.Parameter;
        lock (Asked)
            Asked.Add(new Ask(request.Method.Method, path, bearer, body, Clock.GetUtcNow()));
        if (string.Equals(path, "/ollo/graphql", StringComparison.Ordinal))
            return version == 2
                ? await ToGraphQL(request, text, cancellationToken).ConfigureAwait(false)
                : Json(HttpStatusCode.NotFound, """{ "error": "not_found" }""");
        var get = request.Method == HttpMethod.Get;
        var grant = body?["grant_type"]?.GetValue<string>();
        switch (path)
        {
            case "/ollo/v1" when get && version == 1:
                return Json(HttpStatusCode.OK, new JsonObject { ["name"] = "Tracker", ["version"] = 1, ["features"] = new JsonArray([.. Features.Select(f => (JsonNode?)f)]) }.ToJsonString());
            case "/ollo/v1/device":
                return Json(HttpStatusCode.OK, """
                    { "device_code": "device-1", "user_code": "ABCD-1234", "verification_uri": "https://tracker.example.org/device",
                      "verification_uri_complete": "https://tracker.example.org/device?code=ABCD-1234", "expires_in": 600, "interval": 5 }
                    """);
            case "/ollo/v1/token" when grant is "refresh_token":
                if (RefreshRefused)
                    return Json(HttpStatusCode.BadRequest, """{ "error": "invalid_grant", "message": "That sign-in was revoked." }""");
                return Tokens(string.Create(CultureInfo.InvariantCulture, $"refresh-{++_refreshes + 1}"));
            case "/ollo/v1/token":
                lock (Polls)
                    if (Polls.TryDequeue(out var error))
                        return Json(HttpStatusCode.BadRequest, $$"""{ "error": "{{error}}" }""");
                return Tokens("refresh-1");
            case "/ollo/v1/revoke":
                return RevokeFails ? Json(HttpStatusCode.InternalServerError, """{ "error": "oops" }""") : new HttpResponseMessage(HttpStatusCode.NoContent);
        }
        if (Refuses(bearer))
            return Json(HttpStatusCode.Unauthorized, """{ "error": "unauthorized", "message": "Sign in again." }""");
        if (Sessions(path) is { } session)
            return session;
        if (version != 1)
            return Json(HttpStatusCode.NotFound, """{ "error": "not_found" }""");
        return path switch
        {
            "/ollo/v1/me" => Json(HttpStatusCode.OK, Me),
            "/ollo/v1/repositories" => Json(HttpStatusCode.OK, Repositories),
            "/ollo/v1/items/acme/Widgets/230" => Json(HttpStatusCode.OK, Item),
            "/ollo/v1/answers" when StaleAnswers => Json(HttpStatusCode.Conflict, """{ "error": "stale" }"""),
            "/ollo/v1/answers" => new HttpResponseMessage(HttpStatusCode.NoContent),
            "/ollo/v1/filing" when get => Json(HttpStatusCode.OK, Offers),
            "/ollo/v1/filing" => Json(HttpStatusCode.OK, File()),
            _ when path.StartsWith("/ollo/v1/brief", StringComparison.Ordinal) => Json(HttpStatusCode.OK, Brief),
            _ => Json(HttpStatusCode.NotFound, """{ "error": "not_found" }"""),
        };
    }

    /// <summary>Its live sessions' answers (version 1 on either); null for any other path.</summary>
    private HttpResponseMessage? Sessions(string path) =>
        path switch
        {
            "/ollo/v1/items/acme/Widgets/230/sessions" => Json(HttpStatusCode.OK, """
                { "sessions": [
                    { "id": "s-7", "shape": "review", "name": "Review", "people": ["Kim"], "waitsOn": "1 open thread", "joinable": true },
                    { "id": "s-8", "shape": "brainstorm", "name": "Something new" },
                    { "shape": "spec", "name": "No id" } ] }
                """),
            "/ollo/v1/sessions/s-7" => Json(HttpStatusCode.OK, """
                { "id": "s-7", "shape": "review", "name": "Review", "joinable": true, "targets": [
                    { "type": "thread", "id": "t-1", "title": "src/checkout.ts:42", "text": "Should this keep the zip code?", "state": "open" },
                    { "type": "poll", "id": "x", "title": "?" },
                    { "type": "question", "id": "q-1", "title": "Where should the zip code live?", "options": [ { "label": "Session", "recommended": true } ] } ] }
                """),
            "/ollo/v1/sessions/s-7/join" => Json(HttpStatusCode.OK, """{ "participant": "p-3" }"""),
            "/ollo/v1/sessions/s-7/leave" => new HttpResponseMessage(HttpStatusCode.NoContent),
            "/ollo/v1/sessions/s-7/contributions" when StaleAnswers => Json(HttpStatusCode.Conflict, """{ "error": "stale" }"""),
            "/ollo/v1/sessions/s-7/contributions" => Json(HttpStatusCode.OK, """{ "id": "c-9", "url": "https://tracker.example.org/sessions/7#c-9" }"""),
            _ => null,
        };

    /// <summary>Passes a GraphQL request, as it came, to the contract host.</summary>
    private async Task<HttpResponseMessage> ToGraphQL(HttpRequestMessage request, string text, CancellationToken ct)
    {
        // Trax 1.73.0 can't answer null from a train (its Either refuses null), though the schema's item is nullable
        // and the generated train's output is Item?. Until it can, an item the fake doesn't know is answered here, as
        // the contract host would: null, for a signed-in caller.
        if (JsonNode.Parse(text) is JsonObject { } asked && asked["operationName"]?.GetValue<string>() is "Item"
            && !Refuses(request.Headers.Authorization?.Parameter)
            && ContractAnswers.Item(this, Text(asked, "owner"), Text(asked, "repo"), asked["variables"]?["number"]?.GetValue<int>() ?? 0) is null)
            return Json(HttpStatusCode.OK, """{ "data": { "item": null } }""");
        var invoker = await GraphQLHost(ct).ConfigureAwait(false);
        using var forward = new HttpRequestMessage(HttpMethod.Post, new Uri("http://contract/ollo/graphql"))
        {
            Content = new StringContent(text, Encoding.UTF8, "application/json"),
        };
        foreach (var header in request.Headers)
            forward.Headers.TryAddWithoutValidation(header.Key, header.Value);
        var response = await invoker.SendAsync(forward, ct).ConfigureAwait(false);
        response.RequestMessage = request;
        return response;
    }

    private async Task<HttpMessageInvoker> GraphQLHost(CancellationToken ct)
    {
        if (_toGraphql is { } ready)
            return ready;
        await _starting.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            if (_toGraphql is not null)
                return _toGraphql;
            var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = Environments.Development, ContentRootPath = AppContext.BaseDirectory });
            builder.WebHost.UseTestServer();
            builder.Logging.ClearProviders();
            var services = builder.Services;
            services.AddSingleton(this);
            // Ollo's bearer, as the server's own sign-in would check it: a token it gave and hasn't refused.
            services.AddTraxApiKeyAuth<Bearer>(o => o.HeaderName = "Authorization");
            services.AddTrax(trax =>
                trax.AddEffects(effects => effects.UseInMemory())
                    .AddMediator(mediator => mediator.ScanAssemblies(typeof(OlloContextContract).Assembly).AllowMissingAuthorizationService()));
            services.AddTraxApi();
            services.AddTraxGraphQL(graphql => graphql.AddOlloContextContract());
            var app = builder.Build();
            app.UseAuthentication();
            app.UseAuthorization();
            app.UseTraxGraphQL();
            await app.StartAsync(CancellationToken.None).ConfigureAwait(false);
            _graphql = app;
            _toGraphql = new HttpMessageInvoker(app.GetTestServer().CreateHandler());
            return _toGraphql;
        }
        finally
        {
            _starting.Release();
        }
    }

    /// <summary>Stops the contract host, if one started.</summary>
    public async Task Stop()
    {
        _toGraphql?.Dispose();
        _toGraphql = null;
        if (_graphql is { } app)
        {
            await app.StopAsync(CancellationToken.None).ConfigureAwait(false);
            await app.DisposeAsync().ConfigureAwait(false);
        }
        _graphql = null;
    }

    private static string Text(JsonObject asked, string variable) => asked["variables"]?[variable]?.GetValue<string>() ?? "";

    private HttpResponseMessage Tokens(string refresh) =>
        Json(HttpStatusCode.OK, string.Create(CultureInfo.InvariantCulture, $$"""{ "access_token": "access-{{++_tokens}}", "token_type": "Bearer", "expires_in": 3600, "refresh_token": "{{refresh}}" }"""));

    private static HttpResponseMessage Json(HttpStatusCode status, string json) =>
        new(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

    /// <summary>A caller signs in with a bearer the fake gave and hasn't refused; Kim, whichever it is.</summary>
    private sealed class Bearer(FakeServer server) : ITraxPrincipalResolver<string>
    {
        public ValueTask<TraxPrincipal?> ResolveAsync(string input, CancellationToken ct) =>
            ValueTask.FromResult(
                input.StartsWith("Bearer ", StringComparison.Ordinal) && !server.Refuses(input["Bearer ".Length..])
                    ? new TraxPrincipal("kim", "kim", ["User"])
                    : null);
    }

    /// <summary>
    /// One request, as it came. <see cref="Op"/> names it the same on either version (<c>item</c>, <c>answer</c>,
    /// <c>filingOffers</c>…), and <see cref="Sent"/> is what it carried: a REST body, or a GraphQL mutation's input
    /// without its idempotency key (a query's variables).
    /// </summary>
    public sealed record Ask(string Method, string Path, string? Bearer, JsonNode? Body, DateTimeOffset At)
    {
        public bool GraphQL => string.Equals(Path, "/ollo/graphql", StringComparison.Ordinal);

        public string Op =>
            GraphQL
                ? Body?["operationName"]?.GetValue<string>() is { Length: > 0 } name ? char.ToLowerInvariant(name[0]) + name[1..] : ""
                : RestOp(Method, Path);

        public JsonNode? Sent =>
            !GraphQL ? Body
            : Body?["variables"]?["input"] is JsonObject input ? Without(input, "idempotencyKey")
            : Body?["variables"];

        /// <summary>A GraphQL mutation's idempotency key; null for anything else.</summary>
        public string? Key => GraphQL ? Body?["variables"]?["input"]?["idempotencyKey"]?.GetValue<string>() : null;

        private static JsonObject Without(JsonObject input, string field)
        {
            var copy = (JsonObject)input.DeepClone();
            copy.Remove(field);
            return copy;
        }

        private static string RestOp(string method, string path)
        {
            var rest = path.StartsWith("/ollo/v1", StringComparison.Ordinal) ? path["/ollo/v1".Length..] : path;
            var bare = rest.Split('?')[0];
            var get = string.Equals(method, "GET", StringComparison.Ordinal);
            return bare.Split('/', StringSplitOptions.RemoveEmptyEntries) switch
            {
                [] => "server",
                ["items", _, _, _] => "item",
                ["items", _, _, _, "sessions"] => "sessions",
                ["sessions", _] => "session",
                ["sessions", _, "join"] => "joinSession",
                ["sessions", _, "leave"] => "leaveSession",
                ["sessions", _, "contributions"] => "contribute",
                ["answers"] => "answer",
                ["filing"] => get ? "filingOffers" : "file",
                [var one] => one,
                _ => bare,
            };
        }
    }
}
