using Microsoft.AspNetCore.StaticFiles;
using Microsoft.Net.Http.Headers;

namespace Ollo.Intake;

/// <summary>
/// How long the page's files may be kept. index.html (and every page route, which serves it) is checked again each
/// time, so after an update the Mac app's web view loads the new page instead of a cached old one, which would load the
/// old script; files under assets/ carry a hash of their content in their name, so a kept copy is never stale.
/// </summary>
public static class PageCaching
{
    /// <summary>Kept, but asked about again before each use (a 304 when unchanged).</summary>
    public const string Revalidate = "no-cache";

    /// <summary>Kept for a year without asking: the name changes whenever the content does.</summary>
    public const string Forever = "public, max-age=31536000, immutable";

    /// <summary>For <see cref="StaticFileOptions.OnPrepareResponse"/>.</summary>
    public static void Apply(StaticFileResponseContext context) =>
        context.Context.Response.Headers[HeaderNames.CacheControl] = For(context.Context.Request.Path);

    /// <summary>The Cache-Control for a request's path.</summary>
    public static string For(PathString path) =>
        path.StartsWithSegments("/assets", StringComparison.Ordinal) ? Forever : Revalidate;
}
