using System.ComponentModel.DataAnnotations;
using System.Text.Json.Nodes;
using Trax.StateMachine;
using Trax.StateMachine.Persistence;
using static Trax.StateMachine.Rules;

namespace Ollo.Machines;

/// <summary>
/// The user's filing of a meeting, apart from the meeting itself.
/// <code>
/// Filed ⇄ Archived    (Edit in both, staying put)
/// Filed, Archived --Forget (the meeting was discarded)--> Forgotten (only the key is left)
/// </code>
/// </summary>
/// <remarks>
/// A separate machine because an edit is a transition back into the same state, and re-entering the meeting's
/// <c>Transcribing</c> would invoke Transcribe again. This one invokes nothing, so a title can be set while the
/// recording is still being transcribed. System-owned; the page reaches it only through <c>editMeeting</c> and
/// <c>archiveMeeting</c>, which check the meeting and the project exist first.
/// </remarks>
public sealed class EntryMachine : Machine<EntryState, EntryTrigger>
{
    public const string MachineId = "entry";

    private static readonly Reduction ReplaceAll = SetAll(
        Set((EntryContext c) => c.Title).FromInput((EditEntryInput i) => i.Title),
        Set((EntryContext c) => c.RecordedAt).FromInput((EditEntryInput i) => i.RecordedAt),
        Set((EntryContext c) => c.ProjectKey).FromInput((EditEntryInput i) => i.ProjectKey),
        Set((EntryContext c) => c.Tags).FromInput((EditEntryInput i) => i.Tags),
        Set((EntryContext c) => c.Notes).FromInput((EditEntryInput i) => i.Notes)
    );

    private static readonly Reduction KeepAutoTags = new Reduction.Custom(EntryDeltas.AutoTagName);

    private static readonly Reduction KeepDone = Set((EntryContext c) => c.Done).FromInput((SetDoneInput i) => i.Done);

    private static readonly Reduction KeepSpeakerNames = Set((EntryContext c) => c.SpeakerNames).FromInput((NameSpeakersInput i) => i.Names);

    private static readonly Reduction KeepMarks = Set((EntryContext c) => c.Marks).FromInput((SetMarksInput i) => i.Marks);

    private static readonly Reduction KeepType = Set((EntryContext c) => c.MeetingType).FromInput((SetTypeInput i) => i.Type);

    private static readonly Reduction KeepReviewed = new Reduction.Custom(EntryDeltas.ReviewName);

    private static readonly Reduction KeepTick = new Reduction.Custom(EntryDeltas.TickDoneName);

    private static readonly Reduction AddToMarks = new Reduction.Custom(EntryDeltas.AddMarksName);

    private static readonly Reduction KeepFiled = new Reduction.Custom(EntryDeltas.RecordFiledName);

    private static readonly Reduction ForgetAll = new Reduction.Custom(EntryDeltas.ForgetName);

    public static MachineKey KeyFor(string sha256) => MachineKey.Of(sha256);

    public static JsonObject ContextFor(string sha256, string? recordedAt) =>
        new()
        {
            ["sha256"] = sha256,
            ["recordedAt"] = recordedAt,
            ["tags"] = new JsonArray(),
        };

    protected override void Configure(IMachineBuilder<EntryState, EntryTrigger> m)
    {
        m.Id(MachineId)
            .Version(1)
            .SystemOwned()
            .StartsAt(EntryState.Filed, () => ContextFor(new string('0', 64), recordedAt: null))
            .CustomReducer(EntryDeltas.TickDoneName, EntryDeltas.TickDone)
            .CustomReducer(EntryDeltas.ReviewName, EntryDeltas.Review)
            .CustomReducer(EntryDeltas.AddMarksName, EntryDeltas.AddMarks)
            .CustomReducer(EntryDeltas.AutoTagName, EntryDeltas.AutoTag)
            .CustomReducer(EntryDeltas.RecordFiledName, EntryDeltas.RecordFiled)
            .CustomReducer(EntryDeltas.ForgetName, EntryDeltas.Forget);
        Filed(m);
        Archived(m);
        m.In(EntryState.Forgotten).Context<EntryContext>();
    }

    private static void Filed(IMachineBuilder<EntryState, EntryTrigger> m)
    {
        m.In(EntryState.Filed)
            .Context<EntryContext>()
            .On(EntryTrigger.Forget)
            .Reduce(ForgetAll)
            .To(EntryState.Forgotten)
            .On(EntryTrigger.Edit)
            .WithInput<EditEntryInput>()
            .Reduce(ReplaceAll)
            .To(EntryState.Filed)
            .On(EntryTrigger.SetDone)
            .WithInput<SetDoneInput>()
            .Reduce(KeepDone)
            .To(EntryState.Filed)
            .On(EntryTrigger.TickDone)
            .WithInput<TickDoneInput>()
            .Reduce(KeepTick)
            .To(EntryState.Filed)
            .On(EntryTrigger.AutoTag)
            .WithInput<AutoTagInput>()
            .Reduce(KeepAutoTags)
            .To(EntryState.Filed)
            .On(EntryTrigger.NameSpeakers)
            .WithInput<NameSpeakersInput>()
            .Reduce(KeepSpeakerNames)
            .To(EntryState.Filed)
            .On(EntryTrigger.SetMarks)
            .WithInput<SetMarksInput>()
            .Reduce(KeepMarks)
            .To(EntryState.Filed)
            .On(EntryTrigger.AddMarks)
            .WithInput<AddMarksInput>()
            .Reduce(AddToMarks)
            .To(EntryState.Filed)
            .On(EntryTrigger.SetReviewed)
            .WithInput<SetReviewedInput>()
            .Reduce(KeepReviewed)
            .To(EntryState.Filed)
            .On(EntryTrigger.SetType)
            .WithInput<SetTypeInput>()
            .Reduce(KeepType)
            .To(EntryState.Filed)
            .On(EntryTrigger.RecordFiled)
            .WithInput<RecordFiledInput>()
            .Reduce(KeepFiled)
            .To(EntryState.Filed)
            .On(EntryTrigger.Archive)
            .To(EntryState.Archived);
    }

    private static void Archived(IMachineBuilder<EntryState, EntryTrigger> m)
    {
        m.In(EntryState.Archived)
            .Context<EntryContext>()
            .On(EntryTrigger.Forget)
            .Reduce(ForgetAll)
            .To(EntryState.Forgotten)
            .On(EntryTrigger.Edit)
            .WithInput<EditEntryInput>()
            .Reduce(ReplaceAll)
            .To(EntryState.Archived)
            .On(EntryTrigger.SetDone)
            .WithInput<SetDoneInput>()
            .Reduce(KeepDone)
            .To(EntryState.Archived)
            .On(EntryTrigger.TickDone)
            .WithInput<TickDoneInput>()
            .Reduce(KeepTick)
            .To(EntryState.Archived)
            .On(EntryTrigger.AutoTag)
            .WithInput<AutoTagInput>()
            .Reduce(KeepAutoTags)
            .To(EntryState.Archived)
            .On(EntryTrigger.NameSpeakers)
            .WithInput<NameSpeakersInput>()
            .Reduce(KeepSpeakerNames)
            .To(EntryState.Archived)
            .On(EntryTrigger.SetMarks)
            .WithInput<SetMarksInput>()
            .Reduce(KeepMarks)
            .To(EntryState.Archived)
            .On(EntryTrigger.AddMarks)
            .WithInput<AddMarksInput>()
            .Reduce(AddToMarks)
            .To(EntryState.Archived)
            .On(EntryTrigger.SetReviewed)
            .WithInput<SetReviewedInput>()
            .Reduce(KeepReviewed)
            .To(EntryState.Archived)
            .On(EntryTrigger.SetType)
            .WithInput<SetTypeInput>()
            .Reduce(KeepType)
            .To(EntryState.Archived)
            .On(EntryTrigger.RecordFiled)
            .WithInput<RecordFiledInput>()
            .Reduce(KeepFiled)
            .To(EntryState.Archived)
            .On(EntryTrigger.Restore)
            .To(EntryState.Filed);
    }
}
