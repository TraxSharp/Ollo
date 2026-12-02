using Ollo.Catalog;

namespace Ollo.Cloud;

/// <summary>
/// Where this scope's model requests go (one per train run, or per request): set once the meeting is known, by the
/// code that knows its project (<see cref="For(bool)"/>), and combined with <see cref="RouteScope"/>. Unset is local.
/// </summary>
public sealed class ModelPlace(CloudSetup cloud)
{
    private ModelRoute? _route;

    /// <summary>The cloud model is configured at all.</summary>
    public bool CloudOn => cloud.On;

    /// <summary>
    /// The route of this scope: local without a cloud model; local when this scope or the code around it said local;
    /// cloud only when one of them said cloud.
    /// </summary>
    public ModelRoute Route
    {
        get
        {
            if (!cloud.On)
                return ModelRoute.Local;
            var around = RouteScope.Current;
            if (around == ModelRoute.Local || _route == ModelRoute.Local)
                return ModelRoute.Local;
            return around == ModelRoute.Cloud || _route == ModelRoute.Cloud ? ModelRoute.Cloud : ModelRoute.Local;
        }
    }

    public bool UsesCloud => Route == ModelRoute.Cloud;

    /// <summary>
    /// Sets this scope's route for a meeting of a project that keeps its meetings local, or not. Once local, it stays
    /// local.
    /// </summary>
    public ModelRoute For(bool keepLocal)
    {
        _route = keepLocal || _route == ModelRoute.Local ? ModelRoute.Local : RouteFor(keepLocal);
        return Route;
    }

    /// <summary>Sets this scope's route for a project (null: no project, so not kept local).</summary>
    public async Task<ModelRoute> For(MeetingCatalog catalog, string? projectKey, CancellationToken ct) =>
        For(await catalog.KeepsLocal(projectKey, ct).ConfigureAwait(false));

    /// <summary>The route a meeting of such a project takes: cloud when the cloud model is on and it isn't kept local.</summary>
    public ModelRoute RouteFor(bool keepLocal) => cloud.On && !keepLocal ? ModelRoute.Cloud : ModelRoute.Local;
}
