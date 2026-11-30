using Trax.Api.Auth;
using Trax.StateMachine.Persistence;

namespace Ollo.Auth;

/// <summary>
/// Trax's user-draft trains need a user key even on a host whose machines are all system-owned, as here; this is
/// the documented mapping, and no user-owned machine exists for it to scope.
/// </summary>
public sealed class TraxCallerSnapshotPrincipal(TraxCaller caller) : ISnapshotPrincipal
{
    public string? CurrentUserKey => caller.IsAuthenticated ? caller.Principal?.Id : null;
}
