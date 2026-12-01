using Ollo.Auth;

namespace Ollo.Intake;

/// <summary>
/// "Open in Browser" without the user key in an address the browser keeps in its history:
/// <list type="bullet">
/// <item><c>POST /key-handoff</c>, user key: answers <c>{ "code": "..." }</c>, a one-time code (<see cref="KeyHandoffs"/>).
/// The Mac app opens the page at <c>#handoff=&lt;code&gt;</c>.</item>
/// <item><c>POST /key-handoff/redeem</c>, no key, with <c>{ "code": "..." }</c>: answers <c>{ "key": "..." }</c> and
/// forgets the code, or 404 NO_CODE for one that is unknown, used or expired.</item>
/// </list>
/// </summary>
public static class KeyHandoff
{
    public static void MapKeyHandoff(this IEndpointRouteBuilder app)
    {
        app.MapPost("/key-handoff", Mint).RequireUserKey();
        app.MapPost("/key-handoff/redeem", Redeem).AllowAnonymous();
    }

    // Only the user key holds the User role, so the key to hand over is the configured one.
    private static IResult Mint(KeyHandoffs handoffs, IConfiguration configuration) =>
        configuration["Ollo:Keys:User"] is { Length: > 0 } key
            ? Results.Json(new { code = handoffs.Mint(key) })
            : Results.Json(new { problem = "NO_KEY" }, statusCode: StatusCodes.Status404NotFound);

    private static IResult Redeem(KeyHandoffRedeem body, KeyHandoffs handoffs) =>
        handoffs.Redeem(body.Code) is { } key
            ? Results.Json(new { key })
            : Results.Json(new { problem = "NO_CODE" }, statusCode: StatusCodes.Status404NotFound);
}
