namespace Ollo.Cloud;

/// <summary>Where a model request may go: the local model server, or the cloud model.</summary>
/// <remarks>
/// Unknown is local. A request goes to the cloud only when the code that knows whose meeting it carries has said so
/// (<see cref="ModelPlace"/>, <see cref="RouteScope"/>), and only when no one in the chain said local: a Keep-local
/// project's meetings never reach the cloud, even by mistake.
/// </remarks>
public enum ModelRoute
{
    Local,
    Cloud,
}
