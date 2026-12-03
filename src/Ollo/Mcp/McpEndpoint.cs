using System.Text.Json;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;
using Ollo.Auth;

namespace Ollo.Mcp;

/// <summary>
/// <c>/mcp</c>, user key: your meetings for AI apps (Claude Code, Claude Desktop, Cursor…) over the Model Context
/// Protocol's Streamable HTTP transport, read-only. <c>POST</c> carries one JSON-RPC message and gets its answer as
/// <c>application/json</c> (202 for a notification); <c>GET</c> and <c>DELETE</c> are 405, since the server keeps no
/// session and sends nothing unasked.
/// </summary>
/// <remarks>
/// Held to what every route is: the Host allowlist (which also stops DNS rebinding), and the user key, sent as
/// <c>X-Api-Key</c>. A request from a browser page of another origin is refused (403), and so is more than
/// <see cref="PerMinute"/> requests a minute (429), or a body over <see cref="MostBytes"/> (413).
/// </remarks>
public static class McpEndpoint
{
    public const string Route = "/mcp";

    /// <summary>Requests a minute, for every client together: an AI app asks a few per question.</summary>
    public const int PerMinute = 120;

    /// <summary>A request is one small JSON-RPC message; this is far above any.</summary>
    public const int MostBytes = 64 << 10;

    private const string Policy = "mcp";

    public static IServiceCollection AddMcp(this IServiceCollection services)
    {
        services.AddScoped<McpLibrary>();
        services.AddScoped<McpSearch>();
        services.AddScoped<McpMeetingsAbout>();
        services.AddScoped<McpMeetingTool>();
        services.AddScoped<McpLists>();
        services.AddScoped<McpProtocol>();
        return services.AddRateLimiter(limits =>
            limits.AddFixedWindowLimiter(Policy, window =>
            {
                window.PermitLimit = PerMinute;
                window.Window = TimeSpan.FromMinutes(1);
                window.QueueLimit = 0;
                window.QueueProcessingOrder = QueueProcessingOrder.OldestFirst;
            })
        );
    }

    public static void MapMcp(this IEndpointRouteBuilder app)
    {
        app.MapPost(Route, Post).RequireUserKey().RequireRateLimiting(Policy);
        app.MapMethods(Route, [HttpMethods.Get, HttpMethods.Delete], NoSession).RequireUserKey().RequireRateLimiting(Policy);
        // An AI app that is refused looks here for an OAuth server. There is none: the answer is 404, not the page.
        app.MapGet("/.well-known/oauth-protected-resource/{**rest}", () => Results.NotFound()).AllowAnonymous();
        app.MapGet("/.well-known/oauth-authorization-server/{**rest}", () => Results.NotFound()).AllowAnonymous();
    }

    private static async Task<IResult> Post(HttpRequest request, McpProtocol protocol, CancellationToken ct)
    {
        if (!SameOrigin(request))
            return Results.Json(McpProtocol.Error(id: null, McpProtocol.InvalidRequest, "Not from another site."), statusCode: StatusCodes.Status403Forbidden);
        if (request.ContentType is not { } type || !type.StartsWith("application/json", StringComparison.OrdinalIgnoreCase))
            return Results.StatusCode(StatusCodes.Status415UnsupportedMediaType);
        if (request.ContentLength > MostBytes)
            return Results.StatusCode(StatusCodes.Status413PayloadTooLarge);
        var body = await Body(request, ct).ConfigureAwait(false);
        if (body is null)
            return Results.StatusCode(StatusCodes.Status413PayloadTooLarge);
        JsonDocument message;
        try
        {
            message = JsonDocument.Parse(body);
        }
        catch (JsonException)
        {
            return Results.Json(McpProtocol.Error(id: null, McpProtocol.ParseError, "Not JSON."), statusCode: StatusCodes.Status400BadRequest);
        }
        using (message)
        {
            if (message.RootElement.ValueKind == JsonValueKind.Array)
                return Results.Json(McpProtocol.Error(id: null, McpProtocol.InvalidRequest, "One message per request."), statusCode: StatusCodes.Status400BadRequest);
            var answer = await protocol.Answer(message.RootElement, ct).ConfigureAwait(false);
            return answer is null ? Results.StatusCode(StatusCodes.Status202Accepted) : Results.Json(answer);
        }
    }

    private static IResult NoSession(HttpResponse response)
    {
        response.Headers.Allow = HttpMethods.Post;
        return Results.StatusCode(StatusCodes.Status405MethodNotAllowed);
    }

    /// <summary>
    /// No Origin (an AI app, curl), or this server's own. A browser sends Origin with a cross-site POST, so no page on
    /// another site gets an answer, even one that holds the key.
    /// </summary>
    private static bool SameOrigin(HttpRequest request) =>
        request.Headers.Origin.ToString() is not { Length: > 0 } origin
        || (Uri.TryCreate(origin, UriKind.Absolute, out var uri) && string.Equals(uri.Authority, request.Host.Value, StringComparison.OrdinalIgnoreCase));

    /// <summary>The body, or null when it is over <see cref="MostBytes"/>, whatever the request claimed.</summary>
    private static async Task<byte[]?> Body(HttpRequest request, CancellationToken ct)
    {
        using var copy = new MemoryStream();
        var buffer = new byte[16 << 10];
        int read;
        while ((read = await request.Body.ReadAsync(buffer, ct).ConfigureAwait(false)) > 0)
        {
            if (copy.Length + read > MostBytes)
                return null;
            await copy.WriteAsync(buffer.AsMemory(0, read), ct).ConfigureAwait(false);
        }
        return copy.ToArray();
    }
}
