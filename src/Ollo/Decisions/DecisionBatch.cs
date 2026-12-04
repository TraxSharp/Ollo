using System.Text.Json;
using System.Text.Json.Nodes;
using Trax.Core.Decisions;

namespace Ollo.Decisions;

/// <summary>
/// Puts the questions of several trains run together (one live tick's checks) to the model in as few requests as it
/// can: each train still asks its own typed question, records its own answer and routes on it, but the requests wait
/// here until every run has asked (or finished without asking), and then go out together.
/// </summary>
/// <remarks>
/// <para>With the chat model every request is a generation of its own, seconds each, so all the questions go into one
/// request (<see cref="Merge"/>): the states side by side as <c>s1</c>, <c>s2</c>…, each question told which one it is
/// about. A typed decision model (Nimble) is trained on one state and its questions, so with one only questions about
/// the same state share a request (the live window's tags and its recall question, say), up to its 64.</para>
/// <para>A run is found by the async flow it runs on (<see cref="Run"/>), so the trains need nothing of this:
/// <see cref="BatchingDecider"/> hands a question to the batch of the flow it is asked on, and asks the model straight
/// away outside one, or once the batch has gone out (a second <c>Decide</c> in the same run).</para>
/// </remarks>
public sealed class DecisionBatch
{
    /// <summary>The most questions put to the chat model in one request; more go in another.</summary>
    public const int MostPerChatRequest = 24;

    /// <summary>The most questions in one request to a decision model (System One's limit).</summary>
    public const int MostPerModelRequest = 64;

    private static readonly AsyncLocal<Slot?> Current = new();

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true,
    };

    private readonly Lock _gate = new();
    private readonly IDecider _decider;
    private readonly bool _merge;
    private readonly TimeSpan _wait;
    private readonly TimeProvider _clock;
    private readonly List<Pending> _pending = [];
    private int _expected;
    private bool _closed;
    private Task? _timer;

    private DecisionBatch(IDecider decider, bool mergeStates, int expected, TimeSpan wait, TimeProvider clock)
    {
        _clock = clock;
        _decider = decider;
        _merge = mergeStates;
        _expected = expected;
        _wait = wait;
    }

    /// <summary>How many requests went to <see cref="_decider"/> for this batch (for the tests and the log).</summary>
    public int Requests { get; private set; }

    /// <summary>The batch the current flow's run belongs to, while it is still gathering; null otherwise.</summary>
    internal static DecisionBatch? Active => Current.Value is { Asked: false } slot ? slot.Batch : null;

    /// <summary>
    /// Runs every one of <paramref name="runs"/> at once, each on a flow of its own, and puts their questions to
    /// <paramref name="decider"/> together. A run that fails fails alone; the others still get their answers.
    /// </summary>
    /// <param name="mergeStates">True for the chat model: different states share a request too.</param>
    /// <param name="wait">How long the first question waits for the rest before the batch goes out anyway.</param>
    public static async Task<DecisionBatch> Run(IDecider decider, bool mergeStates, IReadOnlyList<Func<Task>> runs, TimeSpan wait, TimeProvider clock)
    {
        var batch = new DecisionBatch(decider, mergeStates, runs.Count, wait, clock);
        await Task.WhenAll(runs.Select(batch.RunOne)).ConfigureAwait(false);
        return batch;
    }

    private async Task RunOne(Func<Task> run)
    {
        var slot = new Slot(this);
        Current.Value = slot;
        try
        {
            await run().ConfigureAwait(false);
        }
        finally
        {
            // Finished (or failed) without asking: one fewer to wait for.
            if (!slot.Asked)
                Release();
        }
    }

    /// <summary>Takes the question of the run on this flow; answers once the batch has gone out.</summary>
    internal Task<DecisionResult> Ask(DecisionRequest request, CancellationToken ct)
    {
        if (Current.Value is not { } slot)
            return _decider.Decide(request, ct);
        var pending = new Pending(request, new TaskCompletionSource<DecisionResult>(TaskCreationOptions.RunContinuationsAsynchronously));
        bool full;
        lock (_gate)
        {
            slot.Asked = true;
            if (_closed)
                return _decider.Decide(request, ct);
            _pending.Add(pending);
            full = _pending.Count >= _expected;
            if (!full)
                _timer ??= Later(ct);
        }
        if (full)
            _ = Flush(ct);
        return pending.Answer.Task;
    }

    private void Release()
    {
        bool full;
        lock (_gate)
        {
            _expected--;
            full = !_closed && _pending.Count > 0 && _pending.Count >= _expected;
        }
        if (full)
            _ = Flush(CancellationToken.None);
    }

    private async Task Later(CancellationToken ct)
    {
        try
        {
            await Task.Delay(_wait, _clock, ct).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // Flushed below all the same: the waiting runs see their own cancellation.
        }
        await Flush(ct).ConfigureAwait(false);
    }

    private async Task Flush(CancellationToken ct)
    {
        List<Pending> taken;
        lock (_gate)
        {
            if (_closed)
                return;
            _closed = true;
            taken = [.. _pending];
        }
        foreach (var group in _merge ? MergeAll(taken) : SameState(taken))
        {
            try
            {
                Requests++;
                var result = await _decider.Decide(group.Request, ct).ConfigureAwait(false);
                group.Answer(result);
            }
            catch (Exception e)
            {
                group.Fail(e);
            }
        }
    }

    /// <summary>Every question in requests of up to <see cref="MostPerChatRequest"/>, the states side by side.</summary>
    private static IEnumerable<Group> MergeAll(List<Pending> pending)
    {
        var chunk = new List<Pending>();
        foreach (var p in pending)
        {
            if (chunk.Count > 0 && chunk.Sum(c => c.Request.Questions.Count) + p.Request.Questions.Count > MostPerChatRequest)
            {
                yield return Merge(chunk);
                chunk = [];
            }
            chunk.Add(p);
        }
        if (chunk.Count > 0)
            yield return Merge(chunk);
    }

    /// <summary>
    /// One request for several: the states as <c>s1</c>, <c>s2</c>… of one object, each question keyed and worded for
    /// its own. A single request goes as it is.
    /// </summary>
    internal static Group Merge(IReadOnlyList<Pending> pending)
    {
        if (pending.Count == 1)
            return Group.Alone(pending[0]);
        var state = new JsonObject();
        var questions = new List<Question>();
        var keys = new List<(Pending, string Ours, string Theirs)>();
        for (var i = 0; i < pending.Count; i++)
        {
            var name = string.Create(System.Globalization.CultureInfo.InvariantCulture, $"s{i + 1}");
            var request = pending[i].Request;
            state[name] = JsonSerializer.SerializeToNode(request.State, request.State.GetType(), Json);
            foreach (var q in request.Questions)
            {
                var key = $"{name}.{q.Key}";
                questions.Add(Reworded(q, key, $"About {name} in the data: {q.Instructions}"));
                keys.Add((pending[i], key, q.Key));
            }
        }
        Hoist(state, SharedKey);
        return new Group(new DecisionRequest("LiveChecks", state, questions), keys);
    }

    /// <summary>
    /// The field the live checks' states share word for word (the meeting so far): in a merged request it is written
    /// once, beside <c>s1</c>, <c>s2</c>…, rather than once for each of them.
    /// </summary>
    internal const string SharedKey = "meetingSoFar";

    /// <summary>Moves <paramref name="key"/> out of each state to the top, when every state that has it has the same.</summary>
    private static void Hoist(JsonObject state, string key)
    {
        var holders = state.Select(p => p.Value).OfType<JsonObject>().Where(s => s[key] is not null).ToList();
        if (holders.Count < 2 || holders[0][key] is not { } shared || holders.Skip(1).Any(s => !JsonNode.DeepEquals(s[key], shared)))
            return;
        var once = shared.DeepClone();
        foreach (var s in holders)
            s.Remove(key);
        state[key] = once;
    }

    /// <summary>Requests about the same state (written the same as JSON) together, up to <see cref="MostPerModelRequest"/>.</summary>
    private static IEnumerable<Group> SameState(List<Pending> pending)
    {
        var groups = new List<List<Pending>>();
        var byState = new Dictionary<string, List<List<Pending>>>(StringComparer.Ordinal);
        foreach (var p in pending)
        {
            var json = JsonSerializer.Serialize(p.Request.State, p.Request.State.GetType(), Json);
            var shelf = byState.TryGetValue(json, out var found) ? found : byState[json] = [];
            var fits = shelf.FirstOrDefault(g =>
                g.Sum(x => x.Request.Questions.Count) + p.Request.Questions.Count <= MostPerModelRequest
                && !g.SelectMany(x => x.Request.Questions).Any(q => p.Request.Questions.Any(n => string.Equals(n.Key, q.Key, StringComparison.Ordinal))));
            if (fits is null)
            {
                fits = [];
                shelf.Add(fits);
                groups.Add(fits);
            }
            fits.Add(p);
        }
        foreach (var g in groups)
            yield return g.Count == 1
                ? Group.Alone(g[0])
                : new Group(
                    new DecisionRequest("LiveChecks", g[0].Request.State, [.. g.SelectMany(p => p.Request.Questions)]),
                    [.. g.SelectMany(p => p.Request.Questions.Select(q => (p, q.Key, q.Key)))]
                );
    }

    private static Question Reworded(Question q, string key, string instructions) =>
        q switch
        {
            YesNoQuestion y => y with { Key = key, Instructions = instructions },
            ChoiceQuestion c => c with { Key = key, Instructions = instructions },
            ScoreQuestion s => s with { Key = key, Instructions = instructions },
            _ => throw new NotSupportedException($"No merged form for {q.GetType().Name}."),
        };

    private sealed class Slot(DecisionBatch batch)
    {
        public DecisionBatch Batch { get; } = batch;

        public bool Asked { get; set; }
    }

    internal sealed record Pending(DecisionRequest Request, TaskCompletionSource<DecisionResult> Answer);

    /// <summary>One request, and which of its answers goes back to which run under which key.</summary>
    internal sealed record Group(DecisionRequest Request, IReadOnlyList<(Pending Run, string Ours, string Theirs)> Keys)
    {
        public static Group Alone(Pending p) => new(p.Request, [.. p.Request.Questions.Select(q => (p, q.Key, q.Key))]);

        public void Answer(DecisionResult result)
        {
            foreach (var run in Keys.GroupBy(k => k.Run))
            {
                var answers = new Dictionary<string, Answer>(StringComparer.Ordinal);
                foreach (var (_, ours, theirs) in run)
                    if (result.Answers.TryGetValue(ours, out var a))
                        answers[theirs] = a;
                run.Key.Answer.TrySetResult(new DecisionResult(answers));
            }
        }

        public void Fail(Exception e)
        {
            foreach (var run in Keys.Select(k => k.Run).Distinct())
                run.Answer.TrySetException(e);
        }
    }
}
