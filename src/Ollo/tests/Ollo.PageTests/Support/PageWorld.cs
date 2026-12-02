namespace Ollo.PageTests.Support;

/// <summary>
/// What one scenario shares between its steps: the host and Ada's library on it, the browser context and the page, and
/// what Ada has made and been given so far.
/// </summary>
public sealed class PageWorld
{
    private PageHost? _host;
    private IBrowserContext? _context;
    private IPage? _page;

    public PageHost Host
    {
        get => _host ?? throw new InvalidOperationException("The host hasn't started.");
        set => _host = value;
    }

    public Library Library => new(Host);

    public IBrowserContext Context
    {
        get => _context ?? throw new InvalidOperationException("No browser yet.");
        set => _context = value;
    }

    /// <summary>The page, once Ada has opened Ollo.</summary>
    public IPage Page
    {
        get => _page ?? throw new InvalidOperationException("Ada hasn't opened Ollo yet.");
        set => _page = value;
    }

    public bool HasPage => _page is not null;

    /// <summary>Whether Ada uses Ollo in the Mac app (the stand-in for its side of the bridge) rather than a browser.</summary>
    public bool InApp { get; set; }

    /// <summary>Ada's meetings by title, and her projects by name, as the scenario made them.</summary>
    public IDictionary<string, string> Meetings { get; } = new Dictionary<string, string>(StringComparer.Ordinal);

    public IDictionary<string, string> Projects { get; } = new Dictionary<string, string>(StringComparer.Ordinal);

    /// <summary>The last file Ada exported: its name and bytes.</summary>
    public (string Name, byte[] Bytes)? Download { get; set; }

    /// <summary>When Ada started recording (a Stopwatch timestamp), so the recording holds a moment of sound before she stops.</summary>
    public long RecordingSince { get; set; }

    /// <summary>The last link the page asked the browser to open (mailto:, things:…).</summary>
    public string? Link { get; set; }

    /// <summary>How many of the page's messages to the Mac app the steps have read, by kind (share, reminders…).</summary>
    public IDictionary<string, int> Read { get; } = new Dictionary<string, int>(StringComparer.Ordinal);

    /// <summary>The last message of each kind the page sent the Mac app, as the steps read it.</summary>
    public IDictionary<string, System.Text.Json.JsonElement> Messages { get; } = new Dictionary<string, System.Text.Json.JsonElement>(StringComparer.Ordinal);

    /// <summary>What the page logged as errors, kept beside a failed scenario's trace.</summary>
    public IList<string> Console { get; } = [];
}
