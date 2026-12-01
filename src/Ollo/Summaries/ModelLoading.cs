namespace Ollo.Summaries;

/// <summary>
/// With <see cref="Audio.OlloOptions.ModelOnDemand"/>: the model instance this app loaded (and only that one is
/// ever unloaded), when the model was last used, and how many questions are being asked of it now. One per app;
/// <see cref="ModelClient"/> does the loading.
/// </summary>
public sealed class ModelLoading
{
    private int _asking;

    public SemaphoreSlim Lock { get; } = new(1, 1);

    /// <summary>The LM Studio instance id the app loaded, or null when the model is unloaded or was loaded by you.</summary>
    public string? Ours { get; set; }

    public DateTimeOffset LastUsed { get; set; }

    /// <summary>How many questions are being asked now: while any is, the model is never unloaded.</summary>
    public int Asking => Volatile.Read(ref _asking);

    public void Began() => Interlocked.Increment(ref _asking);

    public void Ended() => Interlocked.Decrement(ref _asking);
}
