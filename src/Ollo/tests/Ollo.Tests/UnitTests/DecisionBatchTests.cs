using System.Collections.Concurrent;
using Ollo.Decisions;
using Trax.Core.Decisions;

namespace Ollo.Tests.UnitTests;

/// <summary>A tick's checks, run together, go to the model in as few requests as the model allows.</summary>
[TestFixture]
public class DecisionBatchTests
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(5);

    private sealed record Window(string Lines);

    private sealed record Item(string Text, string Lines);

    private sealed record Remembering(string Lines, string? MeetingSoFar);

    /// <summary>Answers every yes/no with 0.25 times its position in the request, and keeps each request.</summary>
    private sealed class Recording : IDecider
    {
        public ConcurrentQueue<DecisionRequest> Requests { get; } = new();

        public Task<DecisionResult> Decide(DecisionRequest request, CancellationToken cancellationToken)
        {
            Requests.Enqueue(request);
            return Task.FromResult(new DecisionResult(request.Questions.Select((q, i) => (q.Key, (Answer)new YesNoAnswer(0.25 * (i % 4)))).ToDictionary(a => a.Key, a => a.Item2, StringComparer.Ordinal)));
        }
    }

    private static Func<Task> Asking(BatchingDecider decider, object state, string[] keys, ConcurrentDictionary<string, double> answers) =>
        async () =>
        {
            var request = new DecisionRequest("Test", state, [.. keys.Select(k => new YesNoQuestion(k, $"Is it {k}?", Yes: null, No: null))]);
            var result = await decider.Decide(request, CancellationToken.None).ConfigureAwait(false);
            foreach (var (key, answer) in result.Answers)
                answers[$"{state}/{key}"] = ((YesNoAnswer)answer).Probability;
        };

    [Test]
    public async Task ForTheChatModel_EveryStateGoesInOneRequest_AndEachRunGetsItsOwnAnswers()
    {
        var model = new Recording();
        var decider = new BatchingDecider(model);
        var answers = new ConcurrentDictionary<string, double>(StringComparer.Ordinal);

        var batch = await DecisionBatch.Run(model, mergeStates: true, [
            Asking(decider, new Window("a"), ["Tag", "Recall"], answers),
            Asking(decider, new Item("x", "a"), ["Status"], answers),
            Asking(decider, new Item("y", "a"), ["Status"], answers),
        ], Wait, TimeProvider.System).ConfigureAwait(false);

        Assert.That(batch.Requests, Is.EqualTo(1));
        var request = model.Requests.Single();
        Assert.That(request.Questions.Select(q => q.Key), Is.EqualTo(new[] { "s1.Tag", "s1.Recall", "s2.Status", "s3.Status" }));
        Assert.That(request.Questions.All(q => q.Instructions.StartsWith("About s", StringComparison.Ordinal)), Is.True);
        Assert.That(answers.Keys, Is.EquivalentTo(new[] { "Window { Lines = a }/Tag", "Window { Lines = a }/Recall", "Item { Text = x, Lines = a }/Status", "Item { Text = y, Lines = a }/Status" }));
    }

    [Test]
    public async Task TheMeetingSoFar_GoesOnceInAMergedRequest_NotOnceAState()
    {
        var model = new Recording();
        var decider = new BatchingDecider(model);
        var answers = new ConcurrentDictionary<string, double>(StringComparer.Ordinal);

        await DecisionBatch.Run(model, mergeStates: true, [
            Asking(decider, new Remembering("a", "Decisions: sessions"), ["Tag"], answers),
            Asking(decider, new Remembering("b", "Decisions: sessions"), ["Status"], answers),
            Asking(decider, new Item("x", "a"), ["Status"], answers),
        ], Wait, TimeProvider.System).ConfigureAwait(false);

        var state = System.Text.Json.JsonSerializer.SerializeToNode(model.Requests.Single().State) as System.Text.Json.Nodes.JsonObject ?? [];
        Assert.That(state[DecisionBatch.SharedKey]?.GetValue<string>(), Is.EqualTo("Decisions: sessions"));
        Assert.That(state["s1"]?[DecisionBatch.SharedKey], Is.Null);
        Assert.That(state["s2"]?[DecisionBatch.SharedKey], Is.Null);
        Assert.That(state["s1"]?["lines"]?.GetValue<string>(), Is.EqualTo("a"));
    }

    [Test]
    public async Task DifferentMemories_StayWithTheirStates()
    {
        var model = new Recording();
        var decider = new BatchingDecider(model);
        var answers = new ConcurrentDictionary<string, double>(StringComparer.Ordinal);

        await DecisionBatch.Run(model, mergeStates: true, [
            Asking(decider, new Remembering("a", "one"), ["Tag"], answers),
            Asking(decider, new Remembering("b", "two"), ["Status"], answers),
        ], Wait, TimeProvider.System).ConfigureAwait(false);

        var state = System.Text.Json.JsonSerializer.SerializeToNode(model.Requests.Single().State) as System.Text.Json.Nodes.JsonObject ?? [];
        Assert.That(state[DecisionBatch.SharedKey], Is.Null);
        Assert.That(state["s2"]?[DecisionBatch.SharedKey]?.GetValue<string>(), Is.EqualTo("two"));
    }

    [Test]
    public async Task ForADecisionModel_OnlyTheSameStateSharesARequest()
    {
        var model = new Recording();
        var decider = new BatchingDecider(model);
        var answers = new ConcurrentDictionary<string, double>(StringComparer.Ordinal);

        var batch = await DecisionBatch.Run(model, mergeStates: false, [
            Asking(decider, new Window("a"), ["Tag"], answers),
            Asking(decider, new Window("a"), ["Recall"], answers),
            Asking(decider, new Item("x", "a"), ["Status"], answers),
            Asking(decider, new Item("y", "a"), ["Status"], answers),
        ], Wait, TimeProvider.System).ConfigureAwait(false);

        Assert.That(batch.Requests, Is.EqualTo(3));
        Assert.That(model.Requests.Select(r => r.Questions.Count).Order(), Is.EqualTo(new[] { 1, 1, 2 }));
        Assert.That(model.Requests.Single(r => r.Questions.Count == 2).Questions.Select(q => q.Key), Is.EquivalentTo(new[] { "Tag", "Recall" }));
        Assert.That(answers, Has.Count.EqualTo(4));
    }

    [Test]
    public async Task TheSameQuestionAboutTheSameState_GoesInAnotherRequest()
    {
        var model = new Recording();
        var decider = new BatchingDecider(model);

        await DecisionBatch.Run(model, mergeStates: false, [
            Asking(decider, new Window("a"), ["Tag"], new(StringComparer.Ordinal)),
            Asking(decider, new Window("a"), ["Tag"], new(StringComparer.Ordinal)),
        ], Wait, TimeProvider.System).ConfigureAwait(false);

        Assert.That(model.Requests, Has.Count.EqualTo(2));
    }

    [Test]
    public async Task ARunThatNeverAsks_DoesNotHoldTheOthersUp()
    {
        var model = new Recording();
        var decider = new BatchingDecider(model);
        var started = TimeProvider.System.GetTimestamp();

        await DecisionBatch.Run(model, mergeStates: true, [
            Asking(decider, new Window("a"), ["Tag"], new(StringComparer.Ordinal)),
            () => Task.CompletedTask,
            () => throw new InvalidOperationException("failed before it asked"),
        ], Wait, TimeProvider.System).ContinueWith(_ => { }, TaskScheduler.Default).ConfigureAwait(false);

        Assert.That(model.Requests, Has.Count.EqualTo(1));
        Assert.That(TimeProvider.System.GetElapsedTime(started), Is.LessThan(Wait));
    }

    [Test]
    public async Task OverTheChatLimit_TheQuestionsGoInSeveralRequests()
    {
        var model = new Recording();
        var decider = new BatchingDecider(model);
        var runs = Enumerable.Range(0, DecisionBatch.MostPerChatRequest + 1).Select(i => Asking(decider, new Item(string.Create(System.Globalization.CultureInfo.InvariantCulture, $"i{i}"), "a"), ["Status"], new(StringComparer.Ordinal))).ToList();

        await DecisionBatch.Run(model, mergeStates: true, runs, Wait, TimeProvider.System).ConfigureAwait(false);

        Assert.That(model.Requests.Select(r => r.Questions.Count), Is.EqualTo(new[] { DecisionBatch.MostPerChatRequest, 1 }));
    }

    [Test]
    public async Task OutsideABatch_TheModelIsAskedStraightAway()
    {
        var model = new Recording();
        var answers = new ConcurrentDictionary<string, double>(StringComparer.Ordinal);

        await Asking(new BatchingDecider(model), new Window("a"), ["Tag"], answers)().ConfigureAwait(false);

        Assert.That(model.Requests.Single().Questions.Single().Key, Is.EqualTo("Tag"));
        Assert.That(answers, Has.Count.EqualTo(1));
    }
}
