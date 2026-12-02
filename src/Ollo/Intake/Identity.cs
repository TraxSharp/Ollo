using System.Security.Cryptography;
using System.Text;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;

namespace Ollo.Intake;

/// <summary>
/// <c>POST /identity</c>, no key: this server proves it holds a key without sending it, so the Mac app, the page and the
/// sync job can tell it from whatever else might answer on its port before they send that key. The body is
/// <c>{"nonce": "&lt;43 base64url characters&gt;", "key": "user" | "sync"}</c>; the answer is
/// <c>{"proof": "&lt;base64url of HMAC-SHA256(key: the key's UTF-8, message: UTF-8 of "ollo-identity:" + nonce)&gt;"}</c>.
/// A bad nonce or key name is 400, a key this server does not have is 404 NO_KEY, and more than
/// <see cref="PerMinute"/> requests a minute are 429. Host filtering applies as on every route.
/// </summary>
public static class Identity
{
    public const string Prefix = "ollo-identity:";

    /// <summary>Proofs per minute, for everyone together: far more than the app, the page and the sync job ask.</summary>
    public const int PerMinute = 60;

    private const string Policy = "identity";

    public static IServiceCollection AddIdentityProof(this IServiceCollection services) =>
        services.AddRateLimiter(limits =>
        {
            limits.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            limits.AddFixedWindowLimiter(Policy, window =>
            {
                window.PermitLimit = PerMinute;
                window.Window = TimeSpan.FromMinutes(1);
                window.QueueLimit = 0;
                window.QueueProcessingOrder = QueueProcessingOrder.OldestFirst;
            });
        });

    public static void MapIdentity(this IEndpointRouteBuilder app) =>
        app.MapPost("/identity", Prove).AllowAnonymous().RequireRateLimiting(Policy);

    /// <summary>The proof for <paramref name="nonce"/> under <paramref name="key"/>, base64url without padding.</summary>
    public static string Proof(string key, string nonce) =>
        System.Buffers.Text.Base64Url.EncodeToString(HMACSHA256.HashData(Encoding.UTF8.GetBytes(key), Encoding.UTF8.GetBytes(Prefix + nonce)));

    private static IResult Prove(IdentityRequest body, IConfiguration configuration)
    {
        if (body.Nonce is not { } nonce || !IsNonce(nonce))
            return Problem("BAD_NONCE", StatusCodes.Status400BadRequest);
        var setting = body.Key switch
        {
            "user" => "Ollo:Keys:User",
            "sync" => "Ollo:Keys:Sync",
            _ => null,
        };
        if (setting is null)
            return Problem("BAD_KEY", StatusCodes.Status400BadRequest);
        return configuration[setting] is { Length: > 0 } key
            ? Results.Json(new { proof = Proof(key, nonce) })
            : Problem("NO_KEY", StatusCodes.Status404NotFound);
    }

    private static IResult Problem(string problem, int status) => Results.Json(new { problem }, statusCode: status);

    /// <summary>Exactly 43 base64url characters: 32 bytes, unpadded.</summary>
    private static bool IsNonce(string nonce) => nonce.Length == 43 && nonce.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_');
}
