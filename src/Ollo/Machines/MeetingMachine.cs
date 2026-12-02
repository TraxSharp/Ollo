using System.Text.Json.Nodes;
using Ollo.Trains.Restore;
using Ollo.Trains.Summarize;
using Ollo.Trains.Transcribe;
using Trax.Core.Extensions;
using Trax.StateMachine;
using Trax.StateMachine.Persistence;
using static Trax.StateMachine.Rules;

namespace Ollo.Machines;

/// <summary>
/// One instance per recording, keyed by the audio's SHA-256, owned by the system.
/// <code>
/// (Announce or import) Announced --Restore (from its note)--> Summarized, or --RestoreTranscript--> Transcribed
/// (Announce) Announced --Arrived--> Transcribing --done------> Transcribed --Summarize--> Summarizing --done--> Summarized
///                                     │  ▲       --failed----> TranscribeFailed --Retry--┐   ▲    --failed/cancelled--> SummarizeFailed
///                                     │  │       --cancelled-> Cancelled -------Retry--┤   └──Summarize── Summarized, SummarizeFailed
///                                     │  └──────────────────────────────────────────────┘
///            Discard from any state but Transcribing and Summarizing ──> Discarded
/// Without the speech tools, Arrived and Retry fire WaitForTools instead: --> WaitingForTools --ToolsReady--> Transcribing
/// </code>
/// </summary>
/// <remarks>
/// <para>
/// System-owned, so no client reaches it through the generic machine mutations: the sync job and the user call
/// role-gated trains (<c>announceMeeting</c>, <c>meetingArrived</c>; the page's recorder <c>startRecording</c>,
/// <c>recordingUploaded</c>; <c>retryMeeting</c>, <c>discardMeeting</c>),
/// which fire the trigger through <see cref="IMachineInstances"/>, as the system, and return the machine's typed
/// refusal when it says no.
/// </para>
/// <para>
/// Only events enter <see cref="MeetingState.Transcribing"/> (Arrived, Retry, ToolsReady), never an outcome, so a failed run is
/// retried by entering it again. Summarizing, which comes next, waits on the model link, so it will be entered by an
/// event from the health train, not chained from this outcome.
/// </para>
/// </remarks>
public sealed class MeetingMachine : Machine<MeetingState, MeetingTrigger>
{
    public const string MachineId = "meeting";

    private static readonly Reduction KeepGist = Set((MeetingContext c) => c.Gist).FromInput((SummarizeOutput o) => o.Gist);

    private static readonly Reduction KeepTranscript = SetAll(
        Set((MeetingContext c) => c.AudioSeconds).FromInput((TranscribeOutput o) => o.AudioSeconds),
        Set((MeetingContext c) => c.Speakers).FromInput((TranscribeOutput o) => o.Speakers),
        Set((MeetingContext c) => c.Chunks).FromInput((TranscribeOutput o) => o.Chunks)
    );

    private static readonly Reduction KeepRestored = SetAll(
        Set((MeetingContext c) => c.AudioSeconds).FromInput((RestoreInput i) => i.AudioSeconds),
        Set((MeetingContext c) => c.Speakers).FromInput((RestoreInput i) => i.Speakers),
        Set((MeetingContext c) => c.Chunks).FromInput((RestoreInput i) => i.Chunks),
        Set((MeetingContext c) => c.Gist).FromInput((RestoreInput i) => i.Gist)
    );

    /// <summary>A discarded meeting keeps only its hash: its file name and gist go with everything made from it.</summary>
    private static readonly Reduction Forget = SetAll(
        Set((MeetingContext c) => c.Gist).ToValue(value: null),
        Set((MeetingContext c) => c.FileName).ToValue(History.RunContent.DiscardedFileName)
    );

    /// <summary>The key a meeting is started and advanced under.</summary>
    public static MachineKey KeyFor(string sha256) => MachineKey.Of(sha256);

    /// <summary>The context a meeting starts with when it is announced.</summary>
    /// <param name="youOnLeft">The page's recorder: your microphone on the left channel, the call on the right.</param>
    public static JsonObject ContextFor(string fileName, long sizeBytes, string sha256, bool youOnLeft = false) =>
        new()
        {
            ["fileName"] = fileName,
            ["sizeBytes"] = sizeBytes,
            ["sha256"] = sha256,
            ["youOnLeft"] = youOnLeft,
        };

    protected override void Configure(IMachineBuilder<MeetingState, MeetingTrigger> m)
    {
        m.Id(MachineId)
            .Version(1)
            .SystemOwned()
            .StartsAt(MeetingState.Announced, () => ContextFor("unknown", 0, new string('0', 64)));
        TranscribeStates(m);
        SummarizeStates(m);
        RestoreStates(m);
        m.In(MeetingState.Discarded).Context<MeetingContext>();
    }

    private static void TranscribeStates(IMachineBuilder<MeetingState, MeetingTrigger> m)
    {
        m.In(MeetingState.Announced)
            .Context<MeetingContext>()
            .On(MeetingTrigger.Arrived)
            .WithInput<ArrivedInput>()
            .When(Input((ArrivedInput i) => i.Sha256).LengthAtLeast(64))
            .Because("Arrived needs the SHA-256 the app computed of the file.")
            .To(MeetingState.Transcribing)
            .On(MeetingTrigger.WaitForTools)
            .To(MeetingState.WaitingForTools)
            .On(MeetingTrigger.Restore)
            .WithInput<RestoreInput>()
            .Reduce(KeepRestored)
            .To(MeetingState.Restoring)
            .On(MeetingTrigger.RestoreTranscript)
            .WithInput<RestoreInput>()
            .Reduce(KeepRestored)
            .To(MeetingState.RestoringTranscript)
            .On(MeetingTrigger.Discard)
            .Reduce(Forget)
            .To(MeetingState.Discarded);

        m.In(MeetingState.WaitingForTools)
            .Context<MeetingContext>()
            .On(MeetingTrigger.ToolsReady)
            .To(MeetingState.Transcribing)
            .On(MeetingTrigger.Discard)
            .Reduce(Forget)
            .To(MeetingState.Discarded);

        m.In(MeetingState.Transcribing)
            .Context<MeetingContext>()
            .Invokes<ITranscribeTrain, TranscribeInput, TranscribeOutput>(ctx => new TranscribeInput
            {
                Sha256 = ctx["sha256"].NotNull().GetValue<string>(),
                YouOnLeft = ctx["youOnLeft"]?.GetValue<bool>() ?? false,
            })
            .OnDone(MeetingState.Transcribed, reduce: KeepTranscript)
            .OnFailed(MeetingState.TranscribeFailed)
            .OnCancelled(MeetingState.Cancelled);

        m.In(MeetingState.Transcribed)
            .Context<MeetingContext>()
            .On(MeetingTrigger.Summarize)
            .To(MeetingState.Summarizing)
            .On(MeetingTrigger.Discard)
            .Reduce(Forget)
            .To(MeetingState.Discarded);

    }

    private static void SummarizeStates(IMachineBuilder<MeetingState, MeetingTrigger> m)
    {
        m.In(MeetingState.Summarizing)
            .Context<MeetingContext>()
            .Invokes<ISummarizeTrain, SummarizeInput, SummarizeOutput>(ctx => new SummarizeInput
            {
                Sha256 = ctx["sha256"].NotNull().GetValue<string>(),
                FileName = ctx["fileName"]?.GetValue<string>() ?? "",
            })
            .OnDone(MeetingState.Summarized, reduce: KeepGist)
            .OnFailed(MeetingState.SummarizeFailed)
            .OnCancelled(MeetingState.SummarizeFailed);

        m.In(MeetingState.Summarized)
            .Context<MeetingContext>()
            .On(MeetingTrigger.Summarize)
            .To(MeetingState.Summarizing)
            .On(MeetingTrigger.Discard)
            .Reduce(Forget)
            .To(MeetingState.Discarded);

        m.In(MeetingState.SummarizeFailed)
            .Context<MeetingContext>()
            .On(MeetingTrigger.Summarize)
            .To(MeetingState.Summarizing)
            .On(MeetingTrigger.Discard)
            .Reduce(Forget)
            .To(MeetingState.Discarded);

        m.In(MeetingState.TranscribeFailed)
            .Context<MeetingContext>()
            .On(MeetingTrigger.Retry)
            .To(MeetingState.Transcribing)
            .On(MeetingTrigger.WaitForTools)
            .To(MeetingState.WaitingForTools)
            .On(MeetingTrigger.Discard)
            .Reduce(Forget)
            .To(MeetingState.Discarded);

        m.In(MeetingState.Cancelled)
            .Context<MeetingContext>()
            .On(MeetingTrigger.Retry)
            .To(MeetingState.Transcribing)
            .On(MeetingTrigger.WaitForTools)
            .To(MeetingState.WaitingForTools)
            .On(MeetingTrigger.Discard)
            .Reduce(Forget)
            .To(MeetingState.Discarded);

    }

    /// <summary>
    /// A meeting brought back from its note (<c>noteImported</c>): its transcript and summary are already written, so
    /// the Restore train only checks them, and its outcome lands where Summarize's or Transcribe's would.
    /// </summary>
    private static void RestoreStates(IMachineBuilder<MeetingState, MeetingTrigger> m)
    {
        m.In(MeetingState.Restoring)
            .Context<MeetingContext>()
            .Invokes<IRestoreMeetingTrain, RestoreMeetingInput, RestoreMeetingOutput>(ctx => new RestoreMeetingInput
            {
                Sha256 = ctx["sha256"].NotNull().GetValue<string>(),
                Summary = true,
            })
            .OnDone(MeetingState.Summarized)
            .OnFailed(MeetingState.SummarizeFailed)
            .OnCancelled(MeetingState.SummarizeFailed);

        m.In(MeetingState.RestoringTranscript)
            .Context<MeetingContext>()
            .Invokes<IRestoreMeetingTrain, RestoreMeetingInput, RestoreMeetingOutput>(ctx => new RestoreMeetingInput
            {
                Sha256 = ctx["sha256"].NotNull().GetValue<string>(),
                Summary = false,
            })
            .OnDone(MeetingState.Transcribed)
            .OnFailed(MeetingState.SummarizeFailed)
            .OnCancelled(MeetingState.SummarizeFailed);
    }
}
