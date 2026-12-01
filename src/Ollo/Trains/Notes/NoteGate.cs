namespace Ollo.Trains.Notes;

/// <summary>
/// One at a time, across the app: the export writing a note and offering it, a fetch moving the note on and deleting
/// the app's copy, and a discard deleting the note and withdrawing it. Each reads the note's file and machine and then
/// changes them, so none may act on what another is halfway through: a fetch would delete the version just offered,
/// or the export would offer the note of a meeting just discarded.
/// </summary>
internal static class NoteGate
{
    private static readonly SemaphoreSlim Gate = new(1, 1);

    public static async Task<T> Run<T>(Func<Task<T>> work, CancellationToken ct)
    {
        await Gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            return await work().ConfigureAwait(false);
        }
        finally
        {
            Gate.Release();
        }
    }
}
