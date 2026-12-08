using System.Globalization;
using System.Text.Json.Nodes;

namespace Ollo.Context.Servers;

/// <summary>
/// The protocol's answers as Ollo's own records, and the bodies Ollo sends (docs/context-servers.md). Ollo knows only
/// what the protocol says: a server's words (an item's state, its notes' labels, who asks a question) are shown as
/// given, and its ids (a question's, a filing offer's <c>how</c>) go back unchanged.
/// </summary>
public static class ContextServerJson
{
    /// <summary>The most notes shown from one item, the most of each, and the most options a question may offer.</summary>
    public const int MostNotes = 20;

    public const int MostNote = 2000;

    public const int MostOptions = 20;

    /// <summary>Discovery's answer; throws when it isn't one (no protocol version).</summary>
    public static ContextServerAbout About(JsonObject answer, string fallbackName)
    {
        if (Number(answer, "version") is not { } version || version < 1)
            throw new InvalidOperationException("It doesn't answer as an Ollo context server (no protocol version at /ollo/v1).");
        return new ContextServerAbout(Text(answer, "name") ?? fallbackName, version, Strings(answer["features"]).ToList());
    }

    /// <summary><c>GET /repositories</c>: each repository, with the names people say for it.</summary>
    public static IReadOnlyList<KnownRepository> Repositories(JsonObject answer) =>
        Objects(answer["repositories"])
            .Select(r => (Owner: Text(r, "owner"), Repo: Text(r, "repo"), Spoken: Strings(r["spoken"]).ToList()))
            .Where(r => r.Owner is not null && r.Repo is not null)
            .Select(r => new KnownRepository(r.Owner ?? "", r.Repo ?? "") { Spoken = r.Spoken })
            .ToList();

    /// <summary><c>GET /items/{owner}/{repo}/{number}</c> as a facet; the question only when the server takes answers.</summary>
    public static ContextFacet Facet(IContextSource source, JsonObject item, bool questions)
    {
        var notes = Objects(item["notes"])
            .Select(n => (Label: Text(n, "label"), Text: Text(n, "text"), Url: Text(n, "url")))
            .Where(n => n.Label is not null && n.Text is not null)
            .Take(MostNotes)
            .Select(n => new ContextNote(n.Label ?? "", FilingText.Cut(n.Text ?? "", MostNote), n.Url))
            .ToList();
        return new ContextFacet
        {
            Source = source.Key, SourceName = source.Name, Kind = Text(item, "kind") is "pullRequest" ? "pullRequest" : "issue",
            Title = Text(item, "title"), State = Text(item, "state"), Url = Text(item, "url"), Notes = notes,
            Question = questions ? Question(item["question"] as JsonObject) : null,
        };
    }

    /// <summary>
    /// An item's question: one thing asked (its text and options; none: answered in words), or several at once (its
    /// parts, answered together in order). Null when there is none or it has no id.
    /// </summary>
    public static ContextQuestion? Question(JsonObject? q)
    {
        if (q is null || Text(q, "id") is not { } id)
            return null;
        var parts = Objects(q["parts"])
            .Select(p => new ContextQuestionPart(Text(p, "text") ?? "", Text(p, "header"), p["multiSelect"] is JsonValue m && m.TryGetValue<bool>(out var multi) && multi, Options(p["options"])))
            .ToList();
        var text = Text(q, "text");
        if (parts.Count == 0 && text is null)
            return null;
        return new ContextQuestion
        {
            Id = id, Asker = Text(q, "asker"),
            Text = text ?? string.Create(CultureInfo.InvariantCulture, $"{parts.Count} questions"),
            Options = parts.Count == 0 ? Options(q["options"]) : [],
            Parts = parts,
        };
    }

    /// <summary><c>POST /answers</c>' body: the question's id as it came, and one answer per part (or one).</summary>
    public static object AnswerBody(ContextQuestion question, IReadOnlyList<ContextAnswer> answers)
    {
        RequireEach(question, answers);
        return new
        {
            question = question.Id,
            answers = answers.Select(a => new { selected = a.Selected.ToArray(), other = string.IsNullOrWhiteSpace(a.Other) ? null : a.Other.Trim() }).ToArray(),
        };
    }

    /// <summary>Throws unless there is one answer per part of the question (or one), before anything is sent.</summary>
    public static void RequireEach(ContextQuestion question, IReadOnlyList<ContextAnswer> answers)
    {
        if (answers.Count != question.Answers)
            throw new InvalidOperationException(string.Create(CultureInfo.InvariantCulture, $"This question asks {question.Answers} things: answer each."));
    }

    /// <summary><c>GET /brief</c>'s items, for the repositories asked; a kind Ollo doesn't have is <see cref="BriefKinds.Other"/>.</summary>
    public static IReadOnlyList<BriefItem> Brief(IContextSource source, JsonObject answer, BriefAsk ask)
    {
        var items = new List<BriefItem>();
        foreach (var item in Objects(answer["items"]))
        {
            var (owner, repo) = (Text(item, "owner"), Text(item, "repo"));
            var repository = owner is not null && repo is not null ? $"{owner}/{repo}" : null;
            if (!ask.Wants(repository))
                continue;
            items.Add(new BriefItem
            {
                Source = source.Key, SourceName = source.Name, Kind = BriefKind(Text(item, "kind")),
                Ref = owner is not null && repo is not null && Number(item, "number") is { } n and > 0 ? new ContextRef(owner, repo, n) : null,
                Title = Text(item, "title") ?? "", Why = Text(item, "why") ?? "", Url = Text(item, "url"),
                At = DateTimeOffset.TryParse(Text(item, "at"), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var at) ? at : null,
            });
        }
        return items;
    }

    /// <summary>A brief item's kind as one of <see cref="BriefKinds"/>: anything else is <see cref="BriefKinds.Other"/>.</summary>
    public static string BriefKind(string? kind) =>
        BriefKinds.Order.FirstOrDefault(k => string.Equals(k, kind, StringComparison.Ordinal)) ?? BriefKinds.Other;

    /// <summary><c>GET /filing</c>'s offers for one kind of work (<see cref="WorkKinds"/>), each as a <see cref="FilingOption"/>.</summary>
    public static IReadOnlyList<FilingOption> Offers(JsonObject answer, string kind) =>
        Offers(answer).Where(o => string.Equals(o.Kind, kind, StringComparison.Ordinal)).Select(o => o.Option).ToList();

    /// <summary><c>GET /filing</c>'s offers of every kind Ollo has (<see cref="WorkKinds"/>), each with its kind.</summary>
    public static IReadOnlyList<(string Kind, FilingOption Option)> Offers(JsonObject answer) =>
        Objects(answer["offers"])
            .Select(o => (Kind: Text(o, "kind"), How: Text(o, "how"), Name: Text(o, "name"), Target: Text(o, "target"), Offer: o))
            .Where(o => WorkKinds.IsKind(o.Kind) && o.How is not null && o.Name is not null && o.Target is "ref" or "repository")
            .Select(o => (o.Kind ?? "", new FilingOption(
                o.How ?? "", o.Name ?? "", OnRef: o.Target is "ref", Titled: Flag(o.Offer, "titled"), Quotes: Flag(o.Offer, "quotes"),
                MaxLength: Math.Max(0, Number(o.Offer, "maxLength") ?? 0))))
            .ToList();

    /// <summary>
    /// <c>POST /filing</c>'s body: the offer (<c>how</c>), the target (a reference or a repository, the other null), the
    /// title (null for an offer that takes none), the text as shown before Send, and the meeting's title and day.
    /// </summary>
    public static object FilingBody(WorkToFile work, FilingOption option) =>
        new
        {
            how = option.How,
            kind = work.Kind,
            @ref = work.Target.Ref?.ToString(),
            repository = work.Target.Ref is null ? work.Target.Repository?.Repository : null,
            title = option.Titled ? work.Title : null,
            text = FilingText.Body(work, option),
            meeting = FilingText.Flat(work.Meeting),
            date = FilingText.Day(work.Date),
        };

    internal static string? Text(JsonObject node, string field) =>
        node[field] is JsonValue value && value.TryGetValue<string>(out var text) && text.Trim().Length > 0 ? text.Trim() : null;

    internal static int? Number(JsonObject node, string field) =>
        node[field] is JsonValue value && value.TryGetValue<int>(out var number) ? number : null;

    private static bool Flag(JsonObject node, string field) => node[field] is JsonValue value && value.TryGetValue<bool>(out var flag) && flag;

    /// <summary>The most sessions read from one item, and the most targets from one session.</summary>
    public const int MostSessions = 10;

    public const int MostTargets = 30;

    /// <summary><c>GET /items/…/sessions</c>: each session with an id and a name.</summary>
    public static IReadOnlyList<WorkSession> Sessions(JsonObject answer) =>
        Objects(answer["sessions"]).Select(s => Session(s)).OfType<WorkSession>().Take(MostSessions).ToList();

    /// <summary>One session (<c>GET /sessions/{id}</c>, or one of an item's list); null without an id or a name.</summary>
    public static WorkSession? Session(JsonObject s)
    {
        if (Text(s, "id") is not { } id || Text(s, "name") is not { } name)
            return null;
        var shape = Text(s, "shape") ?? "other";
        return new WorkSession
        {
            Id = id, Name = FilingText.Cut(name, 200), Shape = WorkSession.Shapes.Contains(shape) ? shape : "other",
            People = Strings(s["people"]).Take(20).Select(p => FilingText.Cut(p, 60)).ToList(),
            WaitsOn = Text(s, "waitsOn") is { } w ? FilingText.Cut(w, 300) : null, Url = Text(s, "url"),
            Joinable = s["joinable"] is JsonValue j && j.TryGetValue<bool>(out var joinable) && joinable,
            Targets = Objects(s["targets"])
                .Select(t => (Type: Text(t, "type"), Id: Text(t, "id"), Title: Text(t, "title"), Node: t))
                .Where(t => t.Type is not null && SessionTarget.Types.Contains(t.Type) && t.Id is not null)
                .Take(MostTargets)
                .Select(t => new SessionTarget
                {
                    Type = t.Type ?? "", Id = t.Id ?? "", Title = FilingText.Cut(t.Title ?? "", 200), Text = FilingText.Cut(Text(t.Node, "text") ?? "", MostNote),
                    State = Text(t.Node, "state") ?? "open", Options = Options(t.Node["options"]),
                })
                .ToList(),
        };
    }

    /// <summary><c>POST /sessions/{id}/contributions</c>' body: the target as it came, and the text the person saw.</summary>
    public static object ContributionBody(SessionContribution c) =>
        new
        {
            participant = c.Participant, kind = c.Kind,
            target = c.TargetType is null || c.TargetId is null ? null : new { type = c.TargetType, id = c.TargetId },
            text = c.Text, options = c.Options,
        };

    private static IReadOnlyList<ContextOption> Options(JsonNode? list) =>
        Objects(list)
            .Select(o => (Label: Text(o, "label"), Description: Text(o, "description"), Recommended: Flag(o, "recommended")))
            .Where(o => o.Label is not null)
            .Take(MostOptions)
            .Select(o => new ContextOption(o.Label ?? "", o.Description, o.Recommended))
            .ToList();

    private static IEnumerable<string> Strings(JsonNode? list) =>
        (list as JsonArray ?? []).Select(s => s is JsonValue v && v.TryGetValue<string>(out var t) ? t.Trim() : null).OfType<string>().Where(s => s.Length > 0);

    private static IEnumerable<JsonObject> Objects(JsonNode? list) => (list as JsonArray ?? []).OfType<JsonObject>();
}
