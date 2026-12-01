namespace Ollo.Summaries;

/// <summary>
/// With <see cref="Audio.OlloOptions.ModelOnDemand"/>: the model instance this app loaded (and only that one is
/// ever unloaded), and when the model was last used. One per app; <see cref="ModelClient"/> does the loading.
/// </summary>
public sealed class ModelLoading
{
    public SemaphoreSlim Lock { get; } = new(1, 1);

    /// <summary>The LM Studio instance id the app loaded, or null when the model is unloaded or was loaded by you.</summary>
    public string? Ours { get; set; }

    public DateTimeOffset LastUsed { get; set; }
}
