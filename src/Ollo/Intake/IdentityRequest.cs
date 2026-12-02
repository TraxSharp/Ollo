namespace Ollo.Intake;

/// <summary>What <c>POST /identity</c> is sent: a fresh nonce, and which key the proof is made with.</summary>
public sealed record IdentityRequest
{
    /// <summary>32 random bytes, base64url without padding: exactly 43 characters.</summary>
    public string? Nonce { get; init; }

    /// <summary><c>user</c> or <c>sync</c>.</summary>
    public string? Key { get; init; }
}
