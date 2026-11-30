using Ollo.Index;
using Ollo.Summaries;
using Ollo.Trains.Checks.FollowUp;
using Ollo.Trains.Library;
using Trax.Core.Functional;
using Trax.Effect.Services.EffectJunction;
using Trax.Mediator.Services.TrainBus;

namespace Ollo.Trains.Summarize.Junctions;

/// <summary>
/// Follows up the project's open action items from its last few meetings: finds where this meeting may talk about each
/// (by meaning with an embedding model, else by shared words), asks <see cref="FollowUpItemTrain"/>, and ticks an item
/// done in its own meeting when this one reports it done.
/// </summary>
public class FollowUpItems(ITrainBus bus, EarlierMeetings earlier, MeetingIndexer indexer, ILogger<FollowUpItems> log)
    : EffectJunction<Review, Unit>
{
    private const string What = "earlier action items";
    private const int Meetings = 6;
    private const int Items = 12;

    private sealed record Open(EarlierMeeting From, ActionItem Item);

    public override async Task<Unit> Run(Review input)
    {
        var open = (await earlier.Of(input, Meetings, CancellationToken).ConfigureAwait(false))
            .SelectMany(m => m.Notes.ActionItems.Where(a => a.Evidence?.Maybe != true && !m.Done.Contains(a.Task.Trim())).Select(a => new Open(m, a)))
            .Take(Items)
            .ToList();
        if (open.Count == 0)
            return Unit.Default;
        var queries = input.Index is null
            ? null
            : await Checking.Try(input, What, log, () => indexer.Queries(open.Select(o => Queries.ForFollowUp(o.Item.Task)).ToList(), CancellationToken)).ConfigureAwait(false);
        for (var i = 0; i < open.Count; i++)
        {
            var (excerpt, at) = Where(input, open[i].Item, queries?[i]);
            if (excerpt.Length == 0)
                continue;
            var item = new OpenItem { Item = $"{open[i].Item.Owner}: {open[i].Item.Task}", AgreedOn = open[i].From.Date.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture), Excerpt = excerpt };
            var answer = await Checking.Try(input, What, log, () => bus.RunAsync<ItemFollowUp>(item, CancellationToken)).ConfigureAwait(false);
            if (answer is null || answer.Status is "NotMentioned" or "Unclear")
                continue;
            var closed = string.Equals(answer.Status, "Done", StringComparison.Ordinal) && await Close(open[i]).ConfigureAwait(false);
            input.FollowUps.Add(new FollowUp
            {
                FromSha256 = open[i].From.Sha256, FromTitle = open[i].From.Title, FromDate = open[i].From.Date,
                Owner = open[i].Item.Owner, Task = open[i].Item.Task, Status = answer.Status, Confidence = answer.Confidence, At = at, Closed = closed,
            });
        }
        return Unit.Default;
    }

    /// <summary>The three stretches of this meeting most like the item, and where the best one starts.</summary>
    private static (string Excerpt, double? At) Where(Review review, ActionItem item, float[]? query)
    {
        if (query is not null && review.Index is { } index)
        {
            var near = index.Nearest(query, MeetingIndex.Turns, atLeast: 0.35, take: 3).ToList();
            return (string.Join("\n…\n", near.Select(n => n.Item.Text)), near.FirstOrDefault().Item?.At);
        }
        var words = Words.Of(item.Task);
        var turns = review.Turns.Select(t => (Turn: t, Score: Words.Overlap(words, Words.Of(t.Text)))).Where(t => t.Score >= 0.15).OrderByDescending(t => t.Score).Take(3).ToList();
        return (review.Excerpt(turns.Select(t => t.Turn.Id)), turns.FirstOrDefault().Turn?.Start);
    }

    private async Task<bool> Close(Open open)
    {
        var answer = await bus
            .RunAsync<Commands.MeetingAnswer>(new SetActionDoneInput { Sha256 = open.From.Sha256, Task = open.Item.Task, Done = true }, CancellationToken)
            .ConfigureAwait(false);
        return answer.Problem is null;
    }
}
