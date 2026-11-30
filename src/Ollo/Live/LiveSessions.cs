using System.Collections.Concurrent;
using Ollo.Audio;
using Microsoft.Extensions.Options;
using SherpaOnnx;

namespace Ollo.Live;

/// <summary>
/// The sessions open now, in memory. Opened and closed by the Live machine's trains; a session that hears nothing for
/// two minutes is dropped by <see cref="LiveEngine"/> (the page's piece every second keeps it open).
/// </summary>
public sealed class LiveSessions(MeetingPaths paths, IOptions<OlloOptions> options, TimeProvider clock)
{
    public static readonly TimeSpan Idle = TimeSpan.FromMinutes(2);

    private readonly ConcurrentDictionary<string, LiveSession> _open = new(StringComparer.Ordinal);

    public bool Any => !_open.IsEmpty;

    /// <summary>Every session open now.</summary>
    public IReadOnlyList<LiveSession> All => _open.Values.ToList();

    public LiveSession Open(string id) =>
        _open.GetOrAdd(id, static (key, self) => new LiveSession(key, self.VadConfig(), self.Clock), this);

    internal DateTimeOffset Now => clock.GetUtcNow();

    private TimeProvider Clock => clock;

    public LiveSession? Find(string id) => _open.TryGetValue(id, out var session) ? session : null;

    /// <summary>Takes the session out; the caller flushes and disposes it.</summary>
    public LiveSession? Take(string id) => _open.TryRemove(id, out var session) ? session : null;

    public IReadOnlyList<LiveSession> IdleSince(DateTimeOffset cutoff) =>
        _open.Values.Where(s => s.LastHeard < cutoff).ToList();

    private VadModelConfig VadConfig()
    {
        var config = new VadModelConfig();
        config.SileroVad.Model = paths.Stt("silero_vad.onnx");
        config.SileroVad.Threshold = 0.5F;
        config.SileroVad.MinSilenceDuration = 0.4F;
        config.SileroVad.MinSpeechDuration = 0.25F;
        config.SileroVad.MaxSpeechDuration = options.Value.LiveMaxSpeechSeconds;
        config.SileroVad.WindowSize = 512;
        config.SampleRate = LiveSession.Rate;
        config.NumThreads = 1;
        config.Debug = 0;
        return config;
    }
}
