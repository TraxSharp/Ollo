using Ollo.Audio;
using Ollo.Catalog;
using Ollo.Cloud;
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
/// <remarks>
/// With the opt-in cloud model on, a waiting meeting outside a Keep-local project goes to the cloud model instead, while
/// it answers: the local link is neither needed nor claimed (the one-card claim is about the local server). Still one
/// summary at a time. A Keep-local meeting waits for the local model, however long.
/// </remarks>
public class StartSummaries(IMachineInstances instances, MeetingCatalog catalog, MeetingPaths paths, ModelClient model, ModelPlace place, CloudStatus cloud)
    : EffectJunction<LinkSeen, HealthOutput>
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

        var waiting = await Waiting().ConfigureAwait(false);
        if (waiting.Count == 0)
            return new HealthOutput { Model = state, Note = "nothing waiting in Transcribed" };
        var (toCloud, toLocal) = await Split(waiting).ConfigureAwait(false);
        if (toCloud.Count > 0 && cloud.Connected && await Start(toCloud, state).ConfigureAwait(false) is { Summarizing: not null } started)
            return started;
        if (!string.Equals(state, nameof(ModelLinkState.Available), StringComparison.Ordinal))
            return new HealthOutput { Model = state, Note = "the model is not available" };
        if (toLocal.Count == 0)
            return new HealthOutput { Model = state, Note = "nothing waiting for the local model" };

        var claim = await Link(ModelLinkTrigger.Claim).ConfigureAwait(false);
        if (claim.Problem is not null)
            return new HealthOutput { Model = state, Note = $"claiming the model was refused ({claim.Problem})" };
        var local = await Start(toLocal, nameof(ModelLinkState.Busy)).ConfigureAwait(false);
        if (local.Summarizing is null)
            await Link(ModelLinkTrigger.Release).ConfigureAwait(false);
        return local.Summarizing is null ? local with { Model = state } : local;
    }

    /// <summary>The meetings waiting in Transcribed; else, once each, one summarized before summaries had tags.</summary>
    private async Task<List<string>> Waiting()
    {
        var waiting = (await catalog.MeetingsIn(MeetingState.Transcribed, CancellationToken).ConfigureAwait(false)).ToList();
        if (waiting.Count == 0)
            foreach (var sha in await catalog.MeetingsIn(MeetingState.Summarized, CancellationToken).ConfigureAwait(false))
                if (await Summarize.SummaryTags.Read(paths.Summary(sha), CancellationToken).ConfigureAwait(false) is { Found: true, Tags: null })
                {
                    waiting.Add(sha);
                    break;
                }
        return waiting;
    }

    /// <summary>Which waiting meetings may go to the cloud model, and which must stay on the local one.</summary>
    private async Task<(List<string> Cloud, List<string> Local)> Split(List<string> waiting)
    {
        if (!place.CloudOn)
            return ([], waiting);
        var (toCloud, toLocal) = (new List<string>(), new List<string>());
        foreach (var sha in waiting)
        {
            var keepLocal = await catalog.MeetingKeepsLocal(sha, CancellationToken).ConfigureAwait(false);
            (place.RouteFor(keepLocal) == ModelRoute.Cloud ? toCloud : toLocal).Add(sha);
        }
        return (toCloud, toLocal);
    }

    /// <summary>The first meeting that takes the move; one that refuses it is left (and named) rather than blocking the rest.</summary>
    private async Task<HealthOutput> Start(List<string> meetings, string state)
    {
        var refused = new List<string>();
        foreach (var sha in meetings)
        {
            var started = await Advance
                .Meeting(instances, sha, MeetingTrigger.Summarize, input: null, CancellationToken)
                .ConfigureAwait(false);
            if (started.Problem is null)
                return new HealthOutput { Model = state, Summarizing = sha, Note = refused.Count == 0 ? null : "refused: " + string.Join(", ", refused) };
            refused.Add($"{sha[..8]} ({started.Problem})");
        }
        return new HealthOutput { Model = state, Note = "refused: " + string.Join(", ", refused) };
    }

    private Task<MeetingAnswer> Link(ModelLinkTrigger trigger) =>
        Advance.Fire<ModelLinkMachine>(instances, ModelLinkMachine.Key, trigger.ToString(), input: null, CancellationToken);
}
