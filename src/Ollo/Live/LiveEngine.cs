using System.Threading.Channels;
using Ollo.Audio;
using Microsoft.Extensions.Options;
using SherpaOnnx;

namespace Ollo.Live;

/// <summary>
/// Decodes finished stretches of speech, one at a time, with Parakeet (the batch transcriber's model) kept loaded while
/// any session is open and unloaded two minutes after the last one closes. One worker, so live decoding never takes
/// more than <see cref="OlloOptions.LiveThreads"/> cores.
/// </summary>
public sealed class LiveEngine(LiveSessions sessions, MeetingPaths paths, IOptions<OlloOptions> options, ILogger<LiveEngine> log)
    : BackgroundService
{
    private readonly Channel<LiveSpeech> _queue = Channel.CreateUnbounded<LiveSpeech>(new() { SingleReader = true });
    // Counted here: a single-reader channel's Reader.Count throws NotSupportedException.
    private int _queued;
    private OfflineRecognizer? _recognizer;
    private DateTimeOffset _lastUsed = sessions.Now;

    /// <summary>Queues speech for decoding; the line shows up in its session when done.</summary>
    internal void Enqueue(IEnumerable<LiveSpeech> speech)
    {
        foreach (var s in speech)
            if (_queue.Writer.TryWrite(s))
                Interlocked.Increment(ref _queued);
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            using var tick = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
            tick.CancelAfter(TimeSpan.FromSeconds(15));
            try
            {
                var speech = await _queue.Reader.ReadAsync(tick.Token).ConfigureAwait(false);
                Interlocked.Decrement(ref _queued);
                Decode(speech);
            }
            catch (OperationCanceledException) when (!stoppingToken.IsCancellationRequested)
            {
                // The quarter-minute housekeeping below.
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                log.LogWarning(e, "Live decoding failed for one stretch of speech");
            }
            // Never let housekeeping end this service: an exception here stops the whole host, and with it any
            // transcription that is running.
            try
            {
                Housekeeping();
            }
            catch (Exception e)
            {
                log.LogWarning(e, "Live housekeeping failed");
            }
        }
        _recognizer?.Dispose();
    }

    private void Decode(LiveSpeech speech)
    {
        _recognizer ??= Load();
        _lastUsed = sessions.Now;
        using var stream = _recognizer.CreateStream();
        stream.AcceptWaveform(LiveSession.Rate, speech.Samples);
        _recognizer.Decode(stream);
        var text = stream.Result.Text.Trim();
        if (text.Length > 0)
            speech.Session.Add(speech, text);
    }

    private void Housekeeping()
    {
        foreach (var idle in sessions.IdleSince(sessions.Now - LiveSessions.Idle))
            if (sessions.Take(idle.Id) is { } session)
            {
                log.LogInformation("Live session {Id} heard nothing for two minutes; closed", session.Id);
                session.Dispose();
            }
        if (_recognizer is not null && !sessions.Any && Volatile.Read(ref _queued) == 0 && sessions.Now - _lastUsed > LiveSessions.Idle)
        {
            _recognizer.Dispose();
            _recognizer = null;
            log.LogInformation("Live transcription model unloaded");
        }
    }

    private OfflineRecognizer Load()
    {
        var model = paths.Stt("sherpa-onnx-nemo-parakeet-tdt-0.6b-v3-int8");
        var config = new OfflineRecognizerConfig();
        config.FeatConfig.SampleRate = LiveSession.Rate;
        config.FeatConfig.FeatureDim = 80;
        config.ModelConfig.Transducer.Encoder = Path.Combine(model, "encoder.int8.onnx");
        config.ModelConfig.Transducer.Decoder = Path.Combine(model, "decoder.int8.onnx");
        config.ModelConfig.Transducer.Joiner = Path.Combine(model, "joiner.int8.onnx");
        config.ModelConfig.Tokens = Path.Combine(model, "tokens.txt");
        config.ModelConfig.ModelType = "nemo_transducer";
        config.ModelConfig.NumThreads = options.Value.LiveThreads;
        config.ModelConfig.Debug = 0;
        config.DecodingMethod = "greedy_search";
        log.LogInformation("Loading the live transcription model");
        return new OfflineRecognizer(config);
    }
}
