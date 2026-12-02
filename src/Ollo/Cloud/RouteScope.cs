namespace Ollo.Cloud;

/// <summary>
/// The route of the code running now and everything it starts (the trains it runs on the bus, each in a scope of its
/// own, and the live tick's checks): set around a call with <see cref="Use"/>, read by <see cref="ModelPlace"/>.
/// </summary>
public static class RouteScope
{
    private static readonly AsyncLocal<ModelRoute?> Ambient = new();

    /// <summary>The route set around the running code, or null.</summary>
    public static ModelRoute? Current => Ambient.Value;

    /// <summary>
    /// Sets <paramref name="route"/> until disposed. Local inside local stays local: a route can be narrowed, never
    /// widened (a cloud route inside a local one is still local).
    /// </summary>
    public static IDisposable Use(ModelRoute route)
    {
        var before = Ambient.Value;
        Ambient.Value = before == ModelRoute.Local ? ModelRoute.Local : route;
        return new Restore(before);
    }

    private sealed class Restore(ModelRoute? before) : IDisposable
    {
        public void Dispose() => Ambient.Value = before;
    }
}
