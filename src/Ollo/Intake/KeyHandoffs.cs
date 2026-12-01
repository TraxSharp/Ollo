using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;

namespace Ollo.Intake;

/// <summary>
/// One-time codes for "Open in Browser": the Mac app trades the user key for a code, opens the page with the code, and
/// the page trades the code back for the key. A code is good once, for <see cref="Lifetime"/>, and only the newest
/// <see cref="MaxOpen"/> are kept. In memory only: a restart forgets them all.
/// </summary>
public sealed class KeyHandoffs(TimeProvider clock)
{
    public const int MaxOpen = 16;

    public static readonly TimeSpan Lifetime = TimeSpan.FromSeconds(60);

    private readonly Lock _gate = new();
    private readonly List<(byte[] Code, string Key, DateTimeOffset Until)> _open = [];

    /// <summary>A new code for <paramref name="key"/>: 32 random bytes, base64url (43 characters).</summary>
    public string Mint(string key)
    {
        var code = Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(32));
        var now = clock.GetUtcNow();
        lock (_gate)
        {
            _open.RemoveAll(o => o.Until <= now);
            if (_open.Count >= MaxOpen)
                _open.RemoveAt(0);
            _open.Add((Encoding.UTF8.GetBytes(code), key, now + Lifetime));
        }
        return code;
    }

    /// <summary>The key the code was minted for, once; null for a code that is unknown, used or expired.</summary>
    public string? Redeem(string? code)
    {
        if (string.IsNullOrEmpty(code))
            return null;
        var given = Encoding.UTF8.GetBytes(code);
        var now = clock.GetUtcNow();
        lock (_gate)
        {
            _open.RemoveAll(o => o.Until <= now);
            // Every code is compared, each in constant time, so the answer's timing says nothing about any of them.
            var found = -1;
            for (var i = 0; i < _open.Count; i++)
                if (CryptographicOperations.FixedTimeEquals(_open[i].Code, given))
                    found = i;
            if (found < 0)
                return null;
            var key = _open[found].Key;
            _open.RemoveAt(found);
            return key;
        }
    }
}
