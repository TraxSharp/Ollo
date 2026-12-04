using System.Globalization;
using Ollo.Catalog;
using Ollo.Context;
using Ollo.Decisions;
using Ollo.Index;
using Ollo.Summaries;
using Ollo.Trains.Checks.FollowUp;
using Ollo.Trains.Checks.Reversal;
using Ollo.Trains.Live.Owner;
using Ollo.Trains.Live.Questions;
using Ollo.Trains.Live.Recall;
using Ollo.Trains.Live.Sections;
using Ollo.Trains.Live.Tag;
using Trax.Core.Decisions;
using Trax.Effect.Services.ServiceTrain;

namespace Ollo.Live.Agenda;

/// <summary>
/// One live tick for one session: the newest lines go to <see cref="TagLiveTrain"/>, and, with the agenda on, to the
/// agenda's checks, all in one batch (<see cref="LivePlan"/> says what fits and in what order); then a second, smaller
/// batch follows up what the first found (who took a task on, whether a decision reverses an earlier one). Each check
/// is a train of its own, run in a scope of its own, and records its decision against its run.
/// </summary>
/// <remarks>A check that fails is logged and skipped; the others still land. Nothing here waits on the page.</remarks>
public sealed class LiveChecks(IServiceScopeFactory scopes, TimeProvider clock, ILogger<LiveChecks> log)
{
    /// <summary>Lines before the newest ones, for context.</summary>
    public const int Context = 6;

    /// <summary>TagLive's bars: from <see cref="Flag"/> the moment is offered to note and goes on the agenda; at <see cref="Strong"/> it is noted.</summary>
    public const double Flag = 0.5;

    public const double Strong = 0.85;

    /// <summary>How long the first question of a batch waits for the rest before it goes out anyway.</summary>
    public static readonly TimeSpan Gather = TimeSpan.FromSeconds(5);

    private const int MostText = 300;

    /// <summary>
    /// Runs the checks on the lines from <see cref="LiveSession.Tagged"/> on (the caller made sure there are enough).
    /// <paramref name="routedFor"/> is the project the caller chose the model for (<see cref="Cloud.RouteScope"/>): if
    /// the recording was filed elsewhere since, nothing is asked this tick, and only that project's memory (its Brief,
    /// its earlier decisions and action items) is ever asked about, so a Keep-local project's memory never goes to the
    /// cloud with a recording that is routed there.
    /// </summary>
    public async Task Tick(LiveSession session, IReadOnlyList<LiveLine> lines, string? routedFor, CancellationToken ct)
    {
        var agenda = session.Agenda;
        if (!string.Equals(agenda.ProjectKey, routedFor, StringComparison.Ordinal))
            return; // filed elsewhere since the route was chosen: these lines wait for the next tick, routed for the new project
        var last = lines.Skip(session.Tagged).ToList();
        var before = lines.Take(session.Tagged).TakeLast(Context).ToList();
        session.Tagged = lines.Count;
        if (last.Count == 0)
            return;
        var on = agenda.On;
        if (on)
            await Prepare(agenda, ct, routedFor).ConfigureAwait(false);
        var memory = Memory(agenda, routedFor);
        var soFar = on && await ReadsProse().ConfigureAwait(false) ? agenda.SoFar(session.Notes().Gist) : null;
        var tick = new LiveTick(session, new LiveWindow { Before = Text(before), LastLines = Text(last), MeetingSoFar = soFar }, last[0].Start, Short(last));
        var words = Words.Of(tick.Window.LastLines);
        var plan = LivePlan.First(
            on,
            recall: memory.Items.Count > 0,
            agenda.Following(AgendaKinds.Question, e => string.Equals(e.Status, AgendaKinds.Open, StringComparison.Ordinal) && e.At < tick.At).OrderByDescending(e => e.At).Select(e => e.Id).ToList(),
            routedFor is null || !string.Equals(memory.ProjectKey, routedFor, StringComparison.Ordinal)
                ? []
                : agenda.Following(AgendaKinds.Brief, e => !string.Equals(e.Status, AgendaKinds.Done, StringComparison.Ordinal) && string.Equals(e.Project, routedFor, StringComparison.Ordinal))
                    .OrderByDescending(e => Likeness.Share(Words.Of(e.Text), words)).ThenBy(e => e.Asked).Select(e => e.Id).ToList(),
            agenda.Sections.Select(s => s.Name).ToList(),
            agenda.Following(AgendaKinds.Context, e => Waiting(e) is not null).OrderByDescending(e => e.At ?? double.MaxValue).Select(e => e.Id).ToList()
        );
        await Batch(plan.Select(a => First(tick, a, memory, ct)).ToList()).ConfigureAwait(false);
        if (on)
            await FollowUp(tick, memory, ct).ConfigureAwait(false);
    }

    /// <summary>
    /// Whether this tick's questions go to a model that reads prose (the chat model, local or cloud), which gets the
    /// meeting so far beside the lines; a trained decision model reads only what it was trained on.
    /// </summary>
    private async Task<bool> ReadsProse()
    {
        var scope = scopes.CreateAsyncScope();
        await using (scope.ConfigureAwait(false))
            return Deciders.MergesStates(scope.ServiceProvider);
    }

    /// <summary>The agenda's project memory, only while it is the memory of <paramref name="routedFor"/>; else none.</summary>
    private static ProjectMemory Memory(LiveAgenda agenda, string? routedFor)
    {
        var memory = agenda.Memory;
        return routedFor is not null && string.Equals(memory.ProjectKey, routedFor, StringComparison.Ordinal) ? memory : ProjectMemory.None;
    }

    /// <summary>
    /// The project's memory and the type's sections, read once each time the page changes them (no model: the catalog
    /// and the index). From a tick, only the memory of the project it was routed for (<paramref name="routedFor"/>).
    /// </summary>
    internal Task Prepare(LiveAgenda agenda, CancellationToken ct) => Prepare(agenda, ct, agenda.ProjectKey);

    private async Task Prepare(LiveAgenda agenda, CancellationToken ct, string? routedFor)
    {
        var scope = scopes.CreateAsyncScope();
        await using (scope.ConfigureAwait(false))
        {
            if (agenda.MemoryToRead is { } project && string.Equals(project, routedFor, StringComparison.Ordinal))
                agenda.SetMemory(await scope.ServiceProvider.GetRequiredService<ProjectMemories>().Load(project, ct).ConfigureAwait(false));
            if (agenda.SectionsToRead() is { Due: true, Type: var type })
            {
                var custom = await scope.ServiceProvider.GetRequiredService<MeetingCatalog>().MeetingTypes(ct).ConfigureAwait(false);
                agenda.SetSections(type, MeetingTypes.Find(type, custom)?.Sections ?? []);
            }
        }
    }

    private Func<Task> First(LiveTick tick, PlannedAsk ask, ProjectMemory memory, CancellationToken ct) =>
        ask.Kind switch
        {
            AskKind.Tag => () => Tag(tick, ct),
            AskKind.Recall => () => Recall(tick, memory, ct),
            AskKind.Question => () => Question(tick, (ask.Target ?? ""), ct),
            AskKind.Brief => () => Brief(tick, (ask.Target ?? ""), ct),
            AskKind.Settle => () => Settle(tick.Session.Agenda, tick.Window, tick.At, (ask.Target ?? ""), ct),
            _ => () => Section(tick, (ask.Target ?? ""), ct),
        };

    /// <summary>The second round: who took on each new task, and whether each new decision reverses a recent one.</summary>
    private async Task FollowUp(LiveTick tick, ProjectMemory memory, CancellationToken ct)
    {
        var agenda = tick.Session.Agenda;
        var actions = agenda.Following(AgendaKinds.Action, e => !e.FollowedUp).Select(e => e.Id).ToList();
        var pairs = new List<(AgendaEntry Decision, RememberedItem Earlier)>();
        foreach (var decision in agenda.Following(AgendaKinds.Decision, e => !e.FollowedUp))
        {
            agenda.Change(decision.Id, e => e.FollowedUp = true);
            var vector = memory.Decisions.Any(d => d.Vector is not null) ? await Query(decision.Text, ct).ConfigureAwait(false) : null;
            pairs.AddRange(Likeness.Best(memory.Decisions, decision.Text, vector, Likeness.PairByMeaning, Likeness.PairByWords).Take(2).Select(e => (decision, e)));
        }
        var cards = Answerable(agenda);
        var questions = cards.Count == 0 ? [] : agenda.Following(AgendaKinds.Question, e => !e.FollowedUp).OrderByDescending(e => e.At).Select(e => e.Id).ToList();
        var plan = LivePlan.Second(actions, pairs.Select((_, i) => i.ToString(CultureInfo.InvariantCulture)).ToList(), questions);
        foreach (var q in agenda.Following(AgendaKinds.Question, e => !e.FollowedUp))
            agenda.Change(q.Id, e => e.FollowedUp = true); // a question is asked about once, when it is new
        if (plan.Count == 0)
            return;
        await Batch(plan.Select<PlannedAsk, Func<Task>>(a => a.Kind switch
        {
            AskKind.Owner => () => Owner(tick, a.Target ?? "", ct),
            AskKind.Answer => () => Answer(tick, a.Target ?? "", cards, ct),
            _ => () => Reversal(agenda, pairs[int.Parse(a.Target ?? "0", CultureInfo.InvariantCulture)], ct),
        }).ToList()).ConfigureAwait(false);
    }

    private async Task Tag(LiveTick tick, CancellationToken ct)
    {
        var (tags, run) = await Run<ITagLiveTrain, LiveWindow, LiveTags>(tick.Window, ct).ConfigureAwait(false);
        var on = tick.Session.Agenda.On;
        foreach (var (kind, p) in new[] { (AgendaKinds.Decision, tags.Decision), (AgendaKinds.Action, tags.Action), (AgendaKinds.Question, tags.Question) })
            if (p >= Flag && tick.Session.Flag(kind, tick.At, tick.Said, p, strong: p >= Strong) && on)
                tick.Session.Agenda.Add(new AgendaEntry
                {
                    Id = "", Kind = kind, Text = tick.Said, At = tick.At, Probability = p, Run = run, Lines = tick.Window.LastLines, Before = tick.Window.Before,
                    Status = kind switch { AgendaKinds.Question => AgendaKinds.Open, AgendaKinds.Action => AgendaKinds.Pending, _ => AgendaKinds.Found },
                });
    }

    private async Task Recall(LiveTick tick, ProjectMemory memory, CancellationToken ct)
    {
        var (spotted, run) = await Run<ISpotRecallTrain, LiveWindow, RecallSpotted>(tick.Window, ct).ConfigureAwait(false);
        if (!spotted.Refers)
            return;
        var agenda = tick.Session.Agenda;
        var vector = memory.Items.Any(i => i.Vector is not null) ? await Query(tick.Window.LastLines, ct).ConfigureAwait(false) : null;
        if (Likeness.Best(memory.Items, tick.Window.LastLines, vector, Likeness.RecallByMeaning, Likeness.RecallByWords).FirstOrDefault(i => !agenda.Shows(AgendaKinds.Recall, i.From, i.Text)) is { } best)
            agenda.Add(new AgendaEntry
            {
                Id = "", Kind = AgendaKinds.Recall, Text = best.Text, From = best.From, Now = tick.Said, At = tick.At, Status = AgendaKinds.Found,
                Probability = spotted.Probability, Run = run,
            });
    }

    private async Task Question(LiveTick tick, string id, CancellationToken ct)
    {
        var agenda = tick.Session.Agenda;
        if (agenda.Following(AgendaKinds.Question, e => string.Equals(e.Id, id, StringComparison.Ordinal)).FirstOrDefault() is not { } question)
            return;
        var (fate, _) = await Run<IFollowQuestionTrain, OpenQuestion, QuestionFollowUp>(
            new OpenQuestion { Raised = question.Lines ?? question.Text, NewestLines = tick.Window.LastLines, MeetingSoFar = tick.Window.MeetingSoFar }, ct).ConfigureAwait(false);
        agenda.Change(id, e =>
        {
            e.Asked++;
            if (fate.Fate is AgendaKinds.Answered or AgendaKinds.Dropped)
            {
                e.Status = fate.Fate;
                e.StatusAt = tick.At;
            }
        });
    }

    private async Task Brief(LiveTick tick, string id, CancellationToken ct)
    {
        var agenda = tick.Session.Agenda;
        if (agenda.Following(AgendaKinds.Brief, e => string.Equals(e.Id, id, StringComparison.Ordinal)).FirstOrDefault() is not { } item)
            return;
        var open = new OpenItem
        {
            Item = $"{item.Owner}: {item.Text}", AgreedOn = item.From?.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? "", Excerpt = tick.Window.LastLines,
        };
        var (status, run) = await Run<IFollowUpItemTrain, OpenItem, ItemFollowUp>(open, ct).ConfigureAwait(false);
        agenda.Change(id, e =>
        {
            e.Asked++;
            if (status.Status is "Done" or "Progressed" or "Blocked")
            {
                e.Status = status.Status;
                e.StatusAt = tick.At;
                e.Probability = status.Confidence;
                e.Run = run;
            }
        });
    }

    /// <summary>
    /// Whether the newest lines settle the question a source waits on (a design review's): which of its options the
    /// room agreed on, or, for one that takes words, whether they answer it. The options are the question's own, so the
    /// choice is put together here rather than declared; above <see cref="SuggestAt"/> it shows on the card as a
    /// suggestion, which nothing sends until you press it.
    /// </summary>
    internal async Task Settle(LiveAgenda agenda, LiveWindow lines, double at, string id, CancellationToken ct)
    {
        if (agenda.Following(AgendaKinds.Context, e => string.Equals(e.Id, id, StringComparison.Ordinal)).FirstOrDefault() is not { } entry
            || Waiting(entry) is not { } waiting)
            return;
        var (source, question) = waiting;
        var words = question.Options.Count == 0;
        List<Criterion> options = words
            ? [new Criterion("Answered", "These lines give an answer to the question."), new Criterion(NotYet, "These lines don't answer it.")]
            : [
                .. question.Options.Select((o, i) => new Criterion(
                    string.Create(CultureInfo.InvariantCulture, $"Option{i + 1}"), o.Description is { Length: > 0 } d ? $"{o.Label}: {d}" : o.Label)),
                new Criterion(NotYet, "The lines don't settle on any of these options (yet)."),
            ];
        var asks = new ChoiceQuestion(
            "settled",
            words
                ? "A meeting has this open question from a design session in front of it. Do the newest lines give an answer to it?"
                : "A meeting has this open question from a design session in front of it. Did the people in the newest lines agree on one of these answers? Choose the one they agreed on, or NotYet when they didn't settle it.",
            options);
        var window = new SettleWindow { Question = question.Text, Before = lines.Before, LastLines = lines.LastLines, MeetingSoFar = lines.MeetingSoFar };
        var scope = scopes.CreateAsyncScope();
        DecisionResult result;
        await using (scope.ConfigureAwait(false))
            result = await scope.ServiceProvider.GetRequiredService<IDecider>().Decide(new DecisionRequest("SettleQuestion", window, [asks]), ct).ConfigureAwait(false);
        if (!result.Answers.TryGetValue("settled", out var answer) || answer is not ChoiceAnswer { Choice: var choice, Confidence: var confidence }
            || string.Equals(choice, NotYet, StringComparison.Ordinal) || confidence < SuggestAt)
            return;
        var option = words ? null : question.Options.ElementAtOrDefault(int.Parse(choice.AsSpan("Option".Length), CultureInfo.InvariantCulture) - 1)?.Label;
        if (!words && option is null)
            return;
        agenda.Change(id, e => e.Suggestion = new ContextSuggestion
        {
            Source = source, Question = question.Id, Option = option, Words = words ? Said(lines.LastLines) : null,
            Confidence = Math.Round(confidence, 3, MidpointRounding.AwayFromZero), At = at,
        });
    }

    /// <summary>The choice that means the lines settle nothing.</summary>
    private const string NotYet = "NotYet";

    /// <summary>From this sure on, what a meeting seems to have settled shows on its card.</summary>
    public const double SuggestAt = 0.7;

    /// <summary>
    /// The question a context card's source waits on that the meeting can settle: one that asks one thing (with options,
    /// or words). One of several parts is answered on the card by hand.
    /// </summary>
    internal static (string Source, ContextQuestion Question)? Waiting(AgendaEntry entry) =>
        entry.Card?.Facets.FirstOrDefault(f => f.Question is { Parts.Count: 0 }) is { Question: { } question } facet ? (facet.Source, question) : null;

    /// <summary>The lines without their <c>[m:ss] Speaker:</c> marks, as words to send.</summary>
    internal static string Said(string lines) =>
        string.Join(' ', lines.Split('\n').Select(l => l.IndexOf(']', StringComparison.Ordinal) is var close and >= 0 && l.IndexOf(": ", close, StringComparison.Ordinal) is var colon and >= 0 ? l[(colon + 2)..] : l)).Trim();

    private async Task Section(LiveTick tick, string name, CancellationToken ct)
    {
        var agenda = tick.Session.Agenda;
        if (agenda.Sections.FirstOrDefault(s => string.Equals(s.Name, name, StringComparison.Ordinal)) is not { } section)
            return;
        var window = new SectionWindow { Section = section.Name, Description = section.Instruction, Before = tick.Window.Before, LastLines = tick.Window.LastLines, MeetingSoFar = tick.Window.MeetingSoFar };
        var (match, run) = await Run<IMatchSectionTrain, SectionWindow, SectionMatch>(window, ct).ConfigureAwait(false);
        if (match.Matches)
            agenda.Add(new AgendaEntry
            {
                Id = "", Kind = AgendaKinds.Section, Section = section.Name, Text = tick.Said, At = tick.At, Status = AgendaKinds.Found, Probability = match.Probability, Run = run,
            });
    }

    private async Task Owner(LiveTick tick, string id, CancellationToken ct)
    {
        var agenda = tick.Session.Agenda;
        if (agenda.Following(AgendaKinds.Action, e => string.Equals(e.Id, id, StringComparison.Ordinal)).FirstOrDefault() is not { } action)
            return;
        agenda.Change(id, e => e.FollowedUp = true);
        var (owner, _) = await Run<IFindOwnerTrain, TakenOn, TaskOwner>(new TakenOn { Before = action.Before ?? "", Lines = action.Lines ?? action.Text, MeetingSoFar = tick.Window.MeetingSoFar }, ct).ConfigureAwait(false);
        agenda.Change(id, e => e.Status = owner.Owner);
    }

    /// <summary>The most cards a question may be about: the newest that sources found.</summary>
    public const int MostCards = 3;

    /// <summary>The cards a question may be answered from: found by a source, newest first (never a Keep-local or a suggested one).</summary>
    private static List<AgendaEntry> Answerable(LiveAgenda agenda) =>
        agenda.Following(AgendaKinds.Context, e => e.Status is AgendaKinds.Found && e.Card is { Found: true }).OrderByDescending(e => e.At ?? double.MaxValue).Take(MostCards).ToList();

    /// <summary>
    /// Answers a question just asked in the meeting from a card's sources ("did that fix pass CI?"): the model picks
    /// which card and what about it, then the card is read again (only its reference goes out, never the question) and
    /// what its sources say shows on it. Read-only; never for a recording in a Keep-local project.
    /// </summary>
    private async Task Answer(LiveTick tick, string id, IReadOnlyList<AgendaEntry> cards, CancellationToken ct)
    {
        var scope = scopes.CreateAsyncScope();
        await using (scope.ConfigureAwait(false))
        {
            var catalog = scope.ServiceProvider.GetRequiredService<MeetingCatalog>();
            await Answer(tick.Session.Agenda, tick.Window, tick.At, id, cards, scope.ServiceProvider.GetRequiredService<ContextSources>(), p => catalog.KeepsLocal(p, ct), ct).ConfigureAwait(false);
        }
    }

    internal async Task Answer(LiveAgenda agenda, LiveWindow lines, double at, string id, IReadOnlyList<AgendaEntry> cards, ContextSources sources, Func<string?, Task<bool>> keepsLocal, CancellationToken ct)
    {
        if (cards.Count == 0 || agenda.Following(AgendaKinds.Question, e => string.Equals(e.Id, id, StringComparison.Ordinal)).FirstOrDefault() is not { } question)
            return;
        var window = new AnswerWindow
        {
            Question = question.Lines ?? question.Text,
            Cards = string.Join('\n', cards.Select((c, i) => string.Create(CultureInfo.InvariantCulture, $"Card{i + 1}: {c.Text}: {c.Card?.Title}"))),
            MeetingSoFar = lines.MeetingSoFar,
        };
        List<Criterion> which = [.. cards.Select((c, i) => new Criterion(string.Create(CultureInfo.InvariantCulture, $"Card{i + 1}"), $"{c.Text}: {c.Card?.Title}")), new Criterion(NotYet, "None of these cards.")];
        List<Criterion> what =
        [
            new("Checks", "Whether its checks, CI, tests or build passed."),
            new("Review", "Who is reviewing it, or whether it was approved or changes were asked for."),
            new("State", "Whether it is open, merged or closed, or where it stands."),
            new("Assignee", "Who it is assigned to, or who owns it."),
            new(NotYet, "Something else, or not a question a tracker could answer."),
        ];
        var scope = scopes.CreateAsyncScope();
        await using (scope.ConfigureAwait(false))
        {
            var result = await scope.ServiceProvider.GetRequiredService<IDecider>().Decide(new DecisionRequest("AnswerFromSource", window,
            [
                new ChoiceQuestion("card", "Is the question in these lines about one of the issues or pull requests on the cards? Choose the card, or NotYet.", which),
                new ChoiceQuestion("aspect", "What does the question ask about that issue or pull request? Choose NotYet when it is something a tracker couldn't answer.", what),
            ]), ct).ConfigureAwait(false);
            if (!Chosen(result, "card", out var card) || !Chosen(result, "aspect", out var aspect))
                return;
            var entry = cards.ElementAtOrDefault(int.Parse(card.AsSpan("Card".Length), CultureInfo.InvariantCulture) - 1);
            if (entry?.Ref is null || Key(entry.Text) is not { } target || await keepsLocal(agenda.ProjectKey).ConfigureAwait(false))
                return;
            var fresh = await sources.Look(target, ct, fresh: true).ConfigureAwait(false);
            var text = ContextReply.From(fresh, aspect);
            agenda.Change(entry.Id, e =>
            {
                e.Card = fresh;
                if (text is not null)
                    e.Reply = new ContextReply { Asked = Said(question.Lines ?? question.Text), Aspect = aspect, Text = text, At = question.At ?? at };
            });
        }
    }

    /// <summary>A choice the model made sure enough of, and not NotYet.</summary>
    private static bool Chosen(DecisionResult result, string key, out string choice)
    {
        choice = "";
        if (!result.Answers.TryGetValue(key, out var answer) || answer is not ChoiceAnswer { Choice: var c, Confidence: var confidence }
            || string.Equals(c, NotYet, StringComparison.Ordinal) || confidence < SuggestAt)
            return false;
        choice = c;
        return true;
    }

    /// <summary>A card's reference as first named (<c>owner/repo#n</c>).</summary>
    private static ContextRef? Key(string text)
    {
        var hash = text.LastIndexOf('#');
        var slash = text.IndexOf('/', StringComparison.Ordinal);
        return slash > 0 && hash > slash && int.TryParse(text.AsSpan(hash + 1), NumberStyles.None, CultureInfo.InvariantCulture, out var n)
            ? new ContextRef(text[..slash], text[(slash + 1)..hash], n)
            : null;
    }

    private async Task Reversal(LiveAgenda agenda, (AgendaEntry Decision, RememberedItem Earlier) pair, CancellationToken ct)
    {
        if (agenda.Shows(AgendaKinds.Reversal, pair.Earlier.From, pair.Earlier.Text))
            return;
        var ask = new DecisionPair
        {
            Earlier = pair.Earlier.Text, EarlierOn = pair.Earlier.From.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), Today = pair.Decision.Lines ?? pair.Decision.Text,
        };
        var (verdict, run) = await Run<ICompareDecisionsTrain, DecisionPair, ReversalVerdict>(ask, ct).ConfigureAwait(false);
        if (verdict.Reverses)
            agenda.Add(new AgendaEntry
            {
                Id = "", Kind = AgendaKinds.Reversal, Text = pair.Earlier.Text, From = pair.Earlier.From, Now = pair.Decision.Text, At = pair.Decision.At,
                Status = AgendaKinds.Reverses, Probability = verdict.Probability, Run = run,
            });
    }

    /// <summary>Runs the checks together, so their questions go to the model together; a check that fails is logged.</summary>
    private async Task Batch(IReadOnlyList<Func<Task>> runs)
    {
        if (runs.Count == 0)
            return;
        var scope = scopes.CreateAsyncScope();
        await using (scope.ConfigureAwait(false))
        {
            var guarded = runs.Select<Func<Task>, Func<Task>>(run => async () =>
            {
                try
                {
                    await run().ConfigureAwait(false);
                }
                catch (Exception e) when (e is not OperationCanceledException)
                {
                    log.LogWarning(e, "A live check failed; the others still count");
                }
            }).ToList();
            var batch = await DecisionBatch.Run(Deciders.Model(scope.ServiceProvider), Deciders.MergesStates(scope.ServiceProvider), guarded, Gather, clock).ConfigureAwait(false);
            log.LogDebug("Live checks: {Checks} in {Requests} requests", runs.Count, batch.Requests);
        }
    }

    /// <summary>Runs one check's train in a scope of its own; answers its output and its run's id.</summary>
    private async Task<(TOut Output, long? Run)> Run<TTrain, TIn, TOut>(TIn input, CancellationToken ct)
        where TTrain : IServiceTrain<TIn, TOut>
    {
        var scope = scopes.CreateAsyncScope();
        await using (scope.ConfigureAwait(false))
        {
            var train = scope.ServiceProvider.GetRequiredService<TTrain>();
            var output = await train.Run(input, ct).ConfigureAwait(false);
            return (output, train.Metadata?.Id);
        }
    }

    private async Task<float[]?> Query(string text, CancellationToken ct)
    {
        var scope = scopes.CreateAsyncScope();
        await using (scope.ConfigureAwait(false))
            return await scope.ServiceProvider.GetRequiredService<ProjectMemories>().Query(text, ct).ConfigureAwait(false);
    }

    private static string Short(IEnumerable<LiveLine> lines)
    {
        var text = string.Join(' ', lines.Select(l => l.Text));
        return text.Length > MostText ? text[..MostText] + "…" : text;
    }

    /// <summary>Lines as the models read them: <c>[m:ss] You: …</c>.</summary>
    public static string Text(IEnumerable<LiveLine> lines) =>
        string.Join('\n', lines.Select(l => string.Create(CultureInfo.InvariantCulture, $"[{(int)l.Start / 60}:{(int)l.Start % 60:00}] {l.Speaker}: {l.Text}")));
}
