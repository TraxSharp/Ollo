namespace Ollo.Context;

/// <summary>A source you sign in to from Settings (a context server's device sign-in), rather than with a key.</summary>
public interface ISignsIn
{
    /// <summary>Whether its address is set, so a sign-in can start.</summary>
    bool CanSignIn { get; }

    /// <summary>Starts a sign-in; its link and code then show in <see cref="IContextSource.State"/>.</summary>
    Task StartSignIn(CancellationToken ct);

    Task SignOut(CancellationToken ct);
}
