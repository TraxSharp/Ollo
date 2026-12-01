using Microsoft.AspNetCore.HostFiltering;

namespace Ollo.Auth;

/// <summary>
/// What every answer is held to. A request must name one of <c>Ollo:AllowedHosts</c> in its Host header
/// (ASP.NET's host filtering; <c>*</c> turns it off), so a page from another site cannot reach the app under a name of
/// its own that resolves here. And a page the app serves runs only its own scripts and styles and is never shown in a
/// frame (<c>Content-Security-Policy</c>, <c>X-Frame-Options</c>). The console sets its own, stricter policy; it is
/// left as it is.
/// </summary>
public static class HostAndFraming
{
    /// <summary>
    /// The Ollo page's policy: its own files, the recorder's audio worklet and recordings (blob: URLs), and GraphQL
    /// over HTTP and WebSocket to this same host ('self' covers ws: and wss: there).
    /// </summary>
    public const string PagePolicy =
        "default-src 'none'; script-src 'self' blob:; style-src 'self'; img-src 'self' data: blob:; media-src 'self' blob:; "
        + "font-src 'self' data:; connect-src 'self'; manifest-src 'self'; base-uri 'self'; form-action 'self'; "
        + "frame-ancestors 'none'; object-src 'none'";

    public static void AddHostAndFraming(this IServiceCollection services, string allowedHosts) =>
        services.Configure<HostFilteringOptions>(filter =>
            filter.AllowedHosts = allowedHosts.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
        );

    /// <summary>First in the pipeline, so health checks and every route are held to it.</summary>
    public static void UseHostAndFraming(this WebApplication app)
    {
        app.UseHostFiltering();
        app.Use(
            (context, next) =>
            {
                context.Response.OnStarting(() =>
                {
                    var headers = context.Response.Headers;
                    headers.TryAdd("Content-Security-Policy", PagePolicy);
                    headers.TryAdd("X-Frame-Options", "DENY");
                    headers.TryAdd("X-Content-Type-Options", "nosniff");
                    return Task.CompletedTask;
                });
                return next(context);
            }
        );
    }
}
