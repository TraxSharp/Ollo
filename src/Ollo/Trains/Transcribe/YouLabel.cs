namespace Ollo.Trains.Transcribe;

/// <summary>
/// Tells the user's turns from the call's in a page recording. You wear headphones, so your microphone hears only you
/// and the call's channel only the others: a turn whose sound is mostly on the left channel is yours.
/// </summary>
/// <remarks>
/// Each turn is judged on its own, so it does not matter which cluster the diarizer put you in, or whether it split
/// you in two. A turn where both talk keeps the diarizer's label.
/// </remarks>
public static class YouLabel
{
    public const string You = "You";

    /// <summary>The share of a turn's energy that must be on your channel for it to be yours.</summary>
    public const double Share = 0.75;

    private const int BytesPerSecond = 16000 * 2;

    public static async Task<IReadOnlyList<SpeakerTurn>> Apply(
        IReadOnlyList<SpeakerTurn> turns,
        ChannelPcm channels,
        CancellationToken ct
    )
    {
        var left = Open(channels.Left);
        await using (left.ConfigureAwait(false))
        {
            var right = Open(channels.Right);
            await using (right.ConfigureAwait(false))
            {
                var labelled = new List<SpeakerTurn>(turns.Count);
                foreach (var t in turns)
                {
                    var share = await LeftShare(left, right, t.Start, t.End, ct).ConfigureAwait(false);
                    labelled.Add(share >= Share ? t with { Speaker = You } : t);
                }
                return labelled;
            }
        }
    }

    /// <summary>The left channel's share of the energy between two times; 0 when both are silent.</summary>
    public static async Task<double> LeftShare(Stream left, Stream right, double start, double end, CancellationToken ct)
    {
        var l = await Energy(left, start, end, ct).ConfigureAwait(false);
        var r = await Energy(right, start, end, ct).ConfigureAwait(false);
        return l + r <= 0 ? 0 : l / (l + r);
    }

    private static FileStream Open(string path) =>
        new(path, FileMode.Open, FileAccess.Read, FileShare.Read, bufferSize: 1 << 16, useAsync: true);

    private static async Task<double> Energy(Stream pcm, double start, double end, CancellationToken ct)
    {
        var from = Math.Max(0, (long)(start * BytesPerSecond) & ~1L);
        var to = Math.Min(pcm.Length, (long)(end * BytesPerSecond) & ~1L);
        if (to <= from)
            return 0;
        pcm.Seek(from, SeekOrigin.Begin);
        var buffer = new byte[64 * 1024];
        double sum = 0;
        var left = to - from;
        while (left > 0)
        {
            var read = await pcm.ReadAsync(buffer.AsMemory(0, (int)Math.Min(buffer.Length, left)), ct).ConfigureAwait(false);
            if (read <= 0)
                break;
            for (var i = 0; i + 1 < read; i += 2)
            {
                double sample = (short)(buffer[i] | (buffer[i + 1] << 8));
                sum += sample * sample;
            }
            left -= read;
        }
        return sum;
    }
}
