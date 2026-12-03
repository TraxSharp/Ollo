using System.Globalization;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using Ollo.Live.Agenda;
using Ollo.Summaries;
using Ollo.Trains.Checks.FollowUp;
using Ollo.Trains.Checks.Reversal;
using Ollo.Trains.Live.Owner;
using Ollo.Trains.Live.Questions;
using Ollo.Trains.Live.Recall;
using Ollo.Trains.Live.Sections;
using Ollo.Trains.Live.Tag;
using Trax.Effect.Services.ServiceTrain;

namespace Ollo.Tests.Eval;

/// <summary>
/// Reads <c>live-decisions.json</c> into scenes of checks: each check runs one of Ollo's real trains on the scene's
/// lines, as <c>LiveChecks</c> builds its input, and each tick's checks are planned by <see cref="LivePlan"/> itself.
/// </summary>
public static class EvalSet
{
    public static IReadOnlyList<EvalScene> Load(string path, IReadOnlySet<string>? only = null)
    {
        var root = JsonNode.Parse(File.ReadAllText(path)) ?? throw new InvalidDataException("No scenes.");
        return (root["scenes"] as JsonArray ?? [])
            .OfType<JsonObject>()
            .Where(s => only is null || only.Count == 0 || only.Contains(Str(s, "id")))
            .Select(Scene)
            .ToList();
    }

    private static EvalScene Scene(JsonObject s)
    {
        var id = Str(s, "id");
        var window = new LiveWindow { Before = Str(s, "before"), LastLines = Str(s, "last") };
        var checks = new Dictionary<string, EvalCheck>(StringComparer.Ordinal);
        var questions = Items(s, "questions").Select((q, i) => Add(checks, Question(id, i, window, q))).ToList();
        var brief = Items(s, "brief").Select((b, i) => Add(checks, Brief(id, i, window, b))).ToList();
        var sections = Sections(id, Str(s, "type"), window, s["sections"] as JsonObject).Select(c => Add(checks, c)).ToList();
        Add(checks, Tag(id, window, s["tags"] as JsonObject));
        Add(checks, Recall(id, window, s["recall"]));
        var first = LivePlan.First(agenda: true, recall: true, questions, brief, sections);
        var owners = Items(s, "owners").Select((o, i) => Add(checks, Owner(id, i, window, o))).ToList();
        var pairs = Items(s, "pairs").Select((p, i) => Add(checks, Pair(id, i, window, p))).ToList();
        var second = LivePlan.Second(owners, pairs);
        var planned = first.Concat(second).Select(a => Key(id, a)).ToHashSet(StringComparer.Ordinal);
        if (checks.Keys.FirstOrDefault(k => !planned.Contains(k)) is { } left)
            throw new InvalidDataException($"Scene {id} asks more than a tick plans: {left} doesn't fit.");
        return new EvalScene(id, Str(s, "type"), [.. first.Select(a => checks[Key(id, a)])], [.. second.Select(a => checks[Key(id, a)])]);
    }

    private static string Key(string scene, PlannedAsk ask) =>
        ask.Kind switch
        {
            AskKind.Tag => $"{scene}/tag",
            AskKind.Recall => $"{scene}/recall",
            _ => ask.Target ?? "",
        };

    private static string Add(Dictionary<string, EvalCheck> checks, EvalCheck check)
    {
        checks[check.Id] = check;
        return check.Id;
    }

    private static EvalCheck Tag(string scene, LiveWindow window, JsonObject? tags) =>
        new($"{scene}/tag", scene,
            [
                new("TagLive.Decision", "DecisionSettled", YesNo(tags?["decision"])),
                new("TagLive.Action", "ActionAgreed", YesNo(tags?["action"])),
                new("TagLive.Question", "QuestionOpen", YesNo(tags?["question"])),
            ],
            async (services, ct) =>
            {
                var t = await Train<ITagLiveTrain, LiveWindow, LiveTags>(services, window, ct).ConfigureAwait(false);
                return new Dictionary<string, string>(StringComparer.Ordinal)
                {
                    ["DecisionSettled"] = Past(t.Decision, LiveChecks.Flag), ["ActionAgreed"] = Past(t.Action, LiveChecks.Flag), ["QuestionOpen"] = Past(t.Question, LiveChecks.Flag),
                };
            });

    private static EvalCheck Recall(string scene, LiveWindow window, JsonNode? gold) =>
        new($"{scene}/recall", scene, [new("SpotRecall", "RefersToEarlier", YesNo(gold))], async (services, ct) =>
            One("RefersToEarlier", Yes((await Train<ISpotRecallTrain, LiveWindow, RecallSpotted>(services, window, ct).ConfigureAwait(false)).Refers)));

    private static EvalCheck Question(string scene, int i, LiveWindow window, JsonObject q)
    {
        var input = new OpenQuestion { Raised = Str(q, "raised"), NewestLines = window.LastLines };
        return new(Id(scene, "question", i), scene, [new("FollowQuestion", "QuestionFate", Gold(q))], async (services, ct) =>
            One("QuestionFate", (await Train<IFollowQuestionTrain, OpenQuestion, QuestionFollowUp>(services, input, ct).ConfigureAwait(false)).Fate));
    }

    private static EvalCheck Brief(string scene, int i, LiveWindow window, JsonObject b)
    {
        var input = new OpenItem { Item = Str(b, "item"), AgreedOn = Str(b, "agreedOn"), Excerpt = window.LastLines };
        return new(Id(scene, "brief", i), scene, [new("FollowUpItem", "ItemStatus", Gold(b))], async (services, ct) =>
            One("ItemStatus", (await Train<IFollowUpItemTrain, OpenItem, ItemFollowUp>(services, input, ct).ConfigureAwait(false)).Status));
    }

    /// <summary>Every section of the scene's type, as a tick asks them all; the scene labels those it can.</summary>
    private static IEnumerable<EvalCheck> Sections(string scene, string type, LiveWindow window, JsonObject? golds)
    {
        var sections = MeetingTypes.Find(type, [])?.Sections ?? throw new InvalidDataException($"No built-in type {type}.");
        foreach (var section in sections)
        {
            var input = new SectionWindow { Section = section.Name, Description = section.Instruction, Before = window.Before, LastLines = window.LastLines };
            yield return new($"{scene}/section:{section.Name}", scene, [new("MatchSection", "SaysForSection", YesNo(golds?[section.Name]))], async (services, ct) =>
                One("SaysForSection", Yes((await Train<IMatchSectionTrain, SectionWindow, SectionMatch>(services, input, ct).ConfigureAwait(false)).Matches)));
        }
    }

    private static EvalCheck Owner(string scene, int i, LiveWindow window, JsonObject o)
    {
        var input = new TakenOn { Before = o["before"] is null ? window.Before : Str(o, "before"), Lines = o["lines"] is null ? window.LastLines : Str(o, "lines") };
        return new(Id(scene, "owner", i), scene, [new("FindOwner", "ActionOwner", Gold(o))], async (services, ct) =>
            One("ActionOwner", (await Train<IFindOwnerTrain, TakenOn, TaskOwner>(services, input, ct).ConfigureAwait(false)).Owner));
    }

    private static EvalCheck Pair(string scene, int i, LiveWindow window, JsonObject p)
    {
        var input = new DecisionPair { Earlier = Str(p, "earlier"), EarlierOn = Str(p, "earlierOn"), Today = window.LastLines };
        return new(Id(scene, "pair", i), scene, [new("CompareDecisions", "Reverses", YesNo(p["gold"]))], async (services, ct) =>
            One("Reverses", Yes((await Train<ICompareDecisionsTrain, DecisionPair, ReversalVerdict>(services, input, ct).ConfigureAwait(false)).Reverses)));
    }

    /// <summary>Runs one train in a scope of its own, as <c>LiveChecks</c> does.</summary>
    private static async Task<TOut> Train<TTrain, TIn, TOut>(IServiceProvider services, TIn input, CancellationToken ct)
        where TTrain : IServiceTrain<TIn, TOut>
    {
        var scope = services.CreateAsyncScope();
        await using (scope.ConfigureAwait(false))
            return await scope.ServiceProvider.GetRequiredService<TTrain>().Run(input, ct).ConfigureAwait(false);
    }

    private static string Id(string scene, string what, int i) => string.Create(CultureInfo.InvariantCulture, $"{scene}/{what}{i}");

    private static IReadOnlyDictionary<string, string> One(string key, string value) => new Dictionary<string, string>(StringComparer.Ordinal) { [key] = value };

    private static string Past(double p, double bar) => Yes(p >= bar);

    private static string Yes(bool yes) => yes ? "Yes" : "No";

    private static string? YesNo(JsonNode? gold) => gold is null ? null : Yes(gold.GetValue<bool>());

    private static string? Gold(JsonObject o) => o["gold"]?.GetValue<string>();

    private static IEnumerable<JsonObject> Items(JsonObject s, string name) => (s[name] as JsonArray ?? []).OfType<JsonObject>();

    private static string Str(JsonObject o, string name) => Convert.ToString(o[name]?.GetValue<string>(), CultureInfo.InvariantCulture) ?? "";
}
