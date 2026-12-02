namespace Ollo.Cloud;

/// <summary>
/// Whether the cloud model answered last time, kept in memory for the page and for what waits on it, and how many
/// requests may be in flight to it at once. One per app.
/// </summary>
public sealed class CloudStatus(CloudSetup setup)
{
    private readonly Lock _gate = new();
    private DateTimeOffset? _checkedAt;
    private bool _connected;
    private string? _problem;

    /// <summary>Requests in flight to the provider at once (<see cref="CloudOptions.MaxConcurrent"/>).</summary>
    public SemaphoreSlim Slots { get; } = new(setup.MaxConcurrent);

    public DateTimeOffset? CheckedAt
    {
        get
        {
            lock (_gate)
                return _checkedAt;
        }
    }

    /// <summary>The provider answered with the key at the last check or request.</summary>
    public bool Connected
    {
        get
        {
            lock (_gate)
                return setup.On && _connected;
        }
    }

    /// <summary>What went wrong last, in a line (no key, no prompt), or null.</summary>
    public string? Problem
    {
        get
        {
            lock (_gate)
                return _problem;
        }
    }

    public void Seen(bool connected, string? problem, DateTimeOffset at)
    {
        lock (_gate)
        {
            _connected = connected;
            _problem = connected ? null : problem;
            _checkedAt = at;
        }
    }

    /// <summary>Time to ask the provider again: never asked, every 5 minutes while it answers, every 30 seconds while not.</summary>
    public bool Due(DateTimeOffset now)
    {
        lock (_gate)
            return setup.On && (_checkedAt is not { } at || now - at >= (_connected ? TimeSpan.FromMinutes(5) : TimeSpan.FromSeconds(30)));
    }
}
