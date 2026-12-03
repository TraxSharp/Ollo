using Ollo.Live.Agenda;
using SherpaOnnx;

namespace Ollo.Live;

/// <summary>
/// One recording's live transcription: a voice detector per side (you on the left, the call on the right), and the
/// lines decoded so far. The page sends audio in pieces; each finished stretch of speech goes to <see cref="LiveEngine"/>.
/// </summary>
public sealed class LiveSession : IDisposable
{
    public const int Rate = 16000;
    private const int Window = 512;

    private readonly Lock _gate = new();
    private readonly TimeProvider _clock;
    private readonly Side[] _sides;
    private readonly List<LiveLine> _lines = [];
    private readonly List<LiveFlag> _flags = [];
    private string? _gist;
    private bool _disposed;

    internal LiveSession(string id, VadModelConfig vad, TimeProvider clock)
    {
        Id = id;
        _clock = clock;
        _sides = [new Side("You", vad), new Side("Call", vad)];
        LastHeard = _clock.GetUtcNow();
    }

    public string Id { get; }

    public DateTimeOffset LastHeard { get; private set; }

    /// <summary>The recording stopped: no more audio is taken, and the last lines can still be read until it is dropped.</summary>
    public bool Ended { get; private set; }

    /// <summary>
    /// Feeds one piece of both sides (16 kHz mono each, same length); returns the speech that finished in it, or null
    /// when the session ended or was dropped meanwhile (checked under the lock that End and Dispose take).
    /// </summary>
    internal IReadOnlyList<LiveSpeech>? Accept(float[] left, float[] right)
    {
        lock (_gate)
        {
            if (Ended || _disposed)
                return null;
            LastHeard = _clock.GetUtcNow();
            var finished = new List<LiveSpeech>();
            _sides[0].Accept(left, this, finished);
            _sides[1].Accept(right, this, finished);
            return finished;
        }
    }

    /// <summary>Ends the session; returns whatever was still mid-sentence.</summary>
    internal IReadOnlyList<LiveSpeech> End()
    {
        lock (_gate)
        {
            var finished = new List<LiveSpeech>();
            if (Ended || _disposed)
                return finished;
            Ended = true;
            LastHeard = _clock.GetUtcNow();
            foreach (var side in _sides)
                side.Flush(this, finished);
            return finished;
        }
    }

    internal void Add(LiveSpeech speech, string text) =>
        Heard(speech.Speaker, speech.Start, speech.Start + speech.Samples.Length / (double)Rate, text);

    /// <summary>
    /// A line decoded: who ("You" or "Call"), from and to (seconds from Record), and the words. The engine adds each
    /// stretch of speech it decodes; the tests add lines the same way, without audio.
    /// </summary>
    public void Heard(string speaker, double start, double end, string text)
    {
        lock (_gate)
        {
            if (_disposed)
                return;
            var line = new LiveLine(_lines.Count, Math.Round(start, 2, MidpointRounding.AwayFromZero), Math.Round(end, 2, MidpointRounding.AwayFromZero), speaker, text);
            _lines.Add(line);
        }
    }

    /// <summary>The live agenda: what the live checks found, and what the page set for it.</summary>
    public LiveAgenda Agenda { get; } = new();

    /// <summary>How many lines have been read for issues and pull requests (<see cref="LiveContext"/>), and the repository last named.</summary>
    internal int ContextRead { get; set; }

    internal Ollo.Context.KnownRepository? ContextFocus { get; set; }

    /// <summary>How many lines the tagger has read (<see cref="LiveTagger"/>).</summary>
    internal int Tagged { get; set; }

    /// <summary>How many lines the last gist was made from, and when.</summary>
    internal int GistLines { get; set; }

    internal DateTimeOffset GistAt { get; set; }

    internal int LineCount
    {
        get
        {
            lock (_gate)
                return _lines.Count;
        }
    }

    /// <summary>Everything flagged so far, and the latest "so far".</summary>
    public (IReadOnlyList<LiveFlag> Flags, string? Gist) Notes()
    {
        lock (_gate)
            return (_flags.ToList(), _gist);
    }

    /// <summary>
    /// Adds a flag unless one of its kind was flagged within the last minute (one moment, said over several lines);
    /// true when it was added.
    /// </summary>
    internal bool Flag(string kind, double at, string text, double probability, bool strong)
    {
        lock (_gate)
        {
            if (_flags.Exists(f => string.Equals(f.Kind, kind, StringComparison.Ordinal) && Math.Abs(f.At - at) < 60))
                return false;
            _flags.Add(new LiveFlag(_flags.Count, kind, at, text, probability, strong));
            return true;
        }
    }

    internal void SetGist(string gist)
    {
        lock (_gate)
            _gist = gist;
    }

    /// <summary>The lines from <paramref name="after"/> on, in the order they were decoded.</summary>
    public IReadOnlyList<LiveLine> Since(int after)
    {
        lock (_gate)
            return _lines.Skip(Math.Max(0, after)).ToList();
    }

    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed)
                return;
            _disposed = true;
            foreach (var side in _sides)
                side.Dispose();
        }
    }

    private sealed class Side(string speaker, VadModelConfig config) : IDisposable
    {
        private readonly VoiceActivityDetector _vad = new(config, 60);
        private readonly List<float> _pending = [];
        private long _consumed;

        public void Accept(float[] samples, LiveSession session, List<LiveSpeech> finished)
        {
            _pending.AddRange(samples);
            var whole = _pending.Count / Window * Window;
            for (var i = 0; i < whole; i += Window)
                _vad.AcceptWaveform(_pending.GetRange(i, Window).ToArray());
            _pending.RemoveRange(0, whole);
            _consumed += whole;
            Drain(session, finished);
        }

        public void Flush(LiveSession session, List<LiveSpeech> finished)
        {
            _vad.Flush();
            Drain(session, finished);
        }

        private void Drain(LiveSession session, List<LiveSpeech> finished)
        {
            while (!_vad.IsEmpty())
            {
                var segment = _vad.Front();
                finished.Add(new LiveSpeech(session, speaker, segment.Start / (double)Rate, segment.Samples));
                _vad.Pop();
            }
        }

        public void Dispose() => _vad.Dispose();
    }
}
