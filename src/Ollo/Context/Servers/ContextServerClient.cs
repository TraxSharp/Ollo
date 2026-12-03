using System.Globalization;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Ollo.Context.Servers;

/// <summary>
/// Talks to one context server (docs/context-servers.md): JSON under <c>{base}/ollo/v1</c>, with the bearer when one is
/// given. A non-2xx answer throws <see cref="ContextServerRefusedException"/> with the server's <c>error</c> and
/// <c>message</c>. Never logs a token.
/// </summary>
public sealed class ContextServerClient(HttpClient http, Uri server)
{
    /// <summary>Where the protocol lives under the server's address.</summary>
    public const string Root = "/ollo/v1";

    /// <summary>The most of a server's message shown to a person.</summary>
    private const int MostMessage = 300;

    public Uri Address => server;

    /// <summary><c>{base}/ollo/v1{path}</c>; <paramref name="path"/> starts with <c>/</c>, or is empty for discovery.</summary>
    public Uri UrlOf(string path) => new(server.AbsoluteUri.TrimEnd('/') + Root + path);

    /// <summary>Sends one request; answers its JSON object (empty for 204 or a body that isn't one).</summary>
    public async Task<JsonObject> Send(HttpMethod method, string path, object? body, string? token, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(method, UrlOf(path));
        if (body is not null)
            request.Content = JsonContent.Create(body);
        if (token is not null)
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        using var response = await http.SendAsync(request, ct).ConfigureAwait(false);
        var answer = await Read(response, ct).ConfigureAwait(false);
        if (response.IsSuccessStatusCode)
            return answer;
        var status = (int)response.StatusCode;
        var code = Text(answer, "error");
        var message = Text(answer, "message") is { } said
            ? FilingText.Cut(FilingText.Flat(said), MostMessage)
            : string.Create(CultureInfo.InvariantCulture, $"{server.Authority} answered {status}{(code is null ? "" : $" ({code})")}.");
        throw new ContextServerRefusedException(message, status, code);
    }

    private static async Task<JsonObject> Read(HttpResponseMessage response, CancellationToken ct)
    {
        var text = await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
        if (text.Length == 0)
            return [];
        try
        {
            return JsonNode.Parse(text) as JsonObject ?? [];
        }
        catch (JsonException)
        {
            return [];
        }
    }

    private static string? Text(JsonObject node, string field) =>
        node[field] is JsonValue value && value.TryGetValue<string>(out var text) && text.Trim().Length > 0 ? text.Trim() : null;
}
