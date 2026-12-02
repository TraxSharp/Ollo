using Ollo.Catalog;
using Ollo.Machines;
using Trax.StateMachine;
using Trax.StateMachine.Persistence;

namespace Ollo.Trains.Commands.Discard;

/// <summary>
/// A discarded meeting's entry keeps only its key: Forget moves it to Forgotten, dropping the title, notes, tags, marks,
/// speaker names, ticks and reviews. Fired by the discard, and again for every discarded meeting whose entry still has
/// them (one discarded before this, or one a discard missed) by each export and when the app starts.
/// </summary>
internal static class DiscardedEntry
{
    private const int ConflictAttempts = 10;

    /// <summary>Forgets the entry of the meeting <paramref name="sha"/>; true when there was one to forget.</summary>
    public static async Task<bool> Forget(IMachineInstances instances, MeetingCatalog catalog, string sha, CancellationToken ct)
    {
        var conflict = RefusalCode.Conflict.ToWire();
        for (var attempt = 1; attempt <= ConflictAttempts; attempt++)
        {
            if (await catalog.StateOfEntry(sha, ct).ConfigureAwait(false) is not (nameof(EntryState.Filed) or nameof(EntryState.Archived)))
                return false;
            var answer = await Advance
                .Fire<EntryMachine>(instances, EntryMachine.KeyFor(sha), nameof(EntryTrigger.Forget), input: null, ct)
                .ConfigureAwait(false);
            if (!string.Equals(answer.Problem, conflict, StringComparison.Ordinal))
                return answer.Problem is null;
        }
        return false;
    }
}
