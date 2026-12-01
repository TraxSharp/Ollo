using Ollo.Audio;
using Ollo.Catalog;
using Ollo.Machines;
using Ollo.Summaries;
using Ollo.Trains.Commands;
using Trax.Effect.Services.EffectJunction;
using Trax.StateMachine.Persistence;

namespace Ollo.Trains.Health.Junctions;

/// <summary>
/// Keeps the link's claim in step with the meetings: Busy with no meeting summarizing is released; Available with a
/// meeting waiting in Transcribed claims the model and moves that meeting to Summarizing.
/// </summary>
public class StartSummaries(IMachineInstances instances, MeetingCatalog catalog, MeetingPaths paths, ModelClient model) : EffectJunction<LinkSeen, HealthOutput>
{
    public override async Task<HealthOutput> Run(LinkSeen input)
    {
        var state = input.State;
        var summarizing = await catalog.MeetingsIn(MeetingState.Summarizing, CancellationToken).ConfigureAwait(false);
        if (summarizing.Count > 0)
            return new HealthOutput { Model = state, Note = "a summary is already running" };
        // Loaded only while it's needed: the model the app loaded goes once nothing has used it for a while.
        await model.UnloadIfIdle(CancellationToken).ConfigureAwait(false);

        if (string.Equals(state, nameof(ModelLinkState.Busy), StringComparison.Ordinal))
            state = (await Link(ModelLinkTrigger.Release).ConfigureAwait(false)).State ?? state;
        if (!string.Equals(state, nameof(ModelLinkState.Available), StringComparison.Ordinal))
            return new HealthOutput { Model = state, Note = "the model is not available" };

        var waiting = (await catalog.MeetingsIn(MeetingState.Transcribed, CancellationToken).ConfigureAwait(false)).ToList();
        // Then, once each, the meetings summarized before summaries had tags.
        if (waiting.Count == 0)
            foreach (var sha in await catalog.MeetingsIn(MeetingState.Summarized, CancellationToken).ConfigureAwait(false))
                if (await Summarize.SummaryTags.Read(paths.Summary(sha), CancellationToken).ConfigureAwait(false) is { Found: true, Tags: null })
                {
                    waiting.Add(sha);
                    break;
                }
        if (waiting.Count == 0)
            return new HealthOutput { Model = state, Note = "nothing waiting in Transcribed" };

        var claim = await Link(ModelLinkTrigger.Claim).ConfigureAwait(false);
        if (claim.Problem is not null)
            return new HealthOutput { Model = state, Note = $"claiming the model was refused ({claim.Problem})" };
        // The first meeting that takes the move; one that refuses it is left (and named) rather than blocking the rest.
        var refused = new List<string>();
        foreach (var sha in waiting)
        {
            var started = await Advance
                .Meeting(instances, sha, MeetingTrigger.Summarize, input: null, CancellationToken)
                .ConfigureAwait(false);
            if (started.Problem is null)
                return new HealthOutput
                {
                    Model = nameof(ModelLinkState.Busy),
                    Summarizing = sha,
                    Note = refused.Count == 0 ? null : "refused: " + string.Join(", ", refused),
                };
            refused.Add($"{sha[..8]} ({started.Problem})");
        }
        await Link(ModelLinkTrigger.Release).ConfigureAwait(false);
        return new HealthOutput { Model = state, Note = "refused: " + string.Join(", ", refused) };
    }

    private Task<MeetingAnswer> Link(ModelLinkTrigger trigger) =>
        Advance.Fire<ModelLinkMachine>(instances, ModelLinkMachine.Key, trigger.ToString(), input: null, CancellationToken);
}
