using System.Security.Cryptography;

namespace Ollo.Audio;

/// <summary>Hashes a file the way the Mac's sync job does: SHA-256, lowercase hex.</summary>
public sealed class AudioHasher
{
    public async Task<string?> HashIfPresent(string path, CancellationToken cancellationToken)
    {
        if (!File.Exists(path))
            return null;
        var stream = new FileStream(
            path,
            FileMode.Open,
            FileAccess.Read,
            FileShare.Read,
            bufferSize: 1 << 20,
            useAsync: true
        );
        await using (stream.ConfigureAwait(false))
        {
            var hash = await SHA256.HashDataAsync(stream, cancellationToken).ConfigureAwait(false);
            return Convert.ToHexStringLower(hash);
        }
    }
}
