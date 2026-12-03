namespace Ollo.Context;

/// <summary>A source as Settings shows it.</summary>
public sealed record ContextSourceState
{
    public required string Key { get; init; }

    public required string Name { get; init; }

    /// <summary>Set up (it has what it needs to be asked).</summary>
    public required bool Configured { get; init; }

    /// <summary>Who it answers as, once it has said (a GitHub login).</summary>
    public string? SignedInAs { get; init; }

    /// <summary>Where it is: its host.</summary>
    public string? Where { get; init; }

    /// <summary>How many repositories it knows, once read.</summary>
    public int? Repositories { get; init; }

    /// <summary>Why it can't be asked now, in a sentence; null when it can.</summary>
    public string? Problem { get; init; }

    /// <summary>It is signed in to from Settings (<see cref="ISignsIn"/>), and its address is set so a sign-in can start.</summary>
    public bool SignsIn { get; init; }

    /// <summary>A sign-in under way: the code to check and the link to open (a context server's device sign-in).</summary>
    public ContextSignIn? SigningIn { get; init; }
}
