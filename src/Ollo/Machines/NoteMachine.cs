using System.Text.Json.Nodes;
using Trax.StateMachine;
using Trax.StateMachine.Persistence;
using static Trax.StateMachine.Rules;

namespace Ollo.Machines;

/// <summary>
/// One per meeting with a transcript, owned by the system: the meeting's note in Obsidian.
/// <code>
/// (export) Offered --Fetched (sync)--> Delivered --Offer (export, the meeting changed)--> Offered
///             └──Offer──┘ (a newer version before the Mac fetched the last)
/// Offered, Delivered --Withdraw (the meeting was discarded)--> Withdrawn --Removed (sync)--> Gone
/// </code>
/// </summary>
/// <remarks>
/// The Delivery machine of the design, for notes. The export train offers; the Mac's sync job lists what is offered
/// (<c>pendingNotes</c>), copies it, checks its hash, and says <c>noteFetched</c> for that version. Your edits in
/// Obsidian come back the other way (<c>noteEdited</c>) as moves on the meeting's Entry, which the next export offers
/// again as a new version. A discarded meeting's note is withdrawn: the sync job lists those (<c>withdrawnNotes</c>),
/// deletes the vault's copy, and says <c>noteWithdrawn</c>.
/// </remarks>
public sealed class NoteMachine : Machine<NoteState, NoteTrigger>
{
    public const string MachineId = "note";

    private static readonly Reduction KeepOffer = SetAll(
        Set((NoteContext c) => c.Version).FromInput((NoteOfferInput i) => i.Version),
        Set((NoteContext c) => c.Hash).FromInput((NoteOfferInput i) => i.Hash),
        Set((NoteContext c) => c.FileName).FromInput((NoteOfferInput i) => i.FileName)
    );

    /// <summary>A withdrawn note keeps its meeting's hash, not its file name (the meeting's title and date).</summary>
    private static readonly Reduction Forget = Set((NoteContext c) => c.FileName).ToValue(History.RunContent.WithdrawnFileName);

    public static MachineKey KeyFor(string sha256) => MachineKey.Of(sha256);

    public static JsonObject ContextFor(string sha256, int version, string hash, string fileName) =>
        new()
        {
            ["sha256"] = sha256,
            ["version"] = version,
            ["hash"] = hash,
            ["fileName"] = fileName,
        };

    protected override void Configure(IMachineBuilder<NoteState, NoteTrigger> m)
    {
        m.Id(MachineId)
            .Version(1)
            .SystemOwned()
            .StartsAt(NoteState.Offered, () => ContextFor(new string('0', 64), 1, new string('0', 64), "note.md"));

        m.In(NoteState.Offered)
            .Context<NoteContext>()
            .On(NoteTrigger.Offer)
            .WithInput<NoteOfferInput>()
            .Reduce(KeepOffer)
            .To(NoteState.Offered)
            .On(NoteTrigger.Fetched)
            .To(NoteState.Delivered)
            .On(NoteTrigger.Withdraw)
            .Reduce(Forget)
            .To(NoteState.Withdrawn);

        m.In(NoteState.Delivered)
            .Context<NoteContext>()
            .On(NoteTrigger.Offer)
            .WithInput<NoteOfferInput>()
            .Reduce(KeepOffer)
            .To(NoteState.Offered)
            .On(NoteTrigger.Withdraw)
            .Reduce(Forget)
            .To(NoteState.Withdrawn);

        m.In(NoteState.Withdrawn)
            .Context<NoteContext>()
            .On(NoteTrigger.Removed)
            .To(NoteState.Gone);

        m.In(NoteState.Gone).Context<NoteContext>();
    }
}
