using System.Text.Json.Nodes;
using Ollo.Tests.ContextServers.Contract.Models;

namespace Ollo.Tests.ContextServers.Contract;

/// <summary>
/// The fake's data (<see cref="FakeServer"/>'s JSON, which version 1 answers as it is) as the schema's types, so both
/// versions answer the same. A value the schema can't carry is written as a server speaking it would: a question's
/// missing text as empty, a brief kind it doesn't have as <c>OTHER</c>.
/// </summary>
internal static class ContractAnswers
{
    public static Server Server(FakeServer server) => new() { Name = "Tracker", Version = 2, Features = server.Features };

    public static Person Me() => new() { Login = Text(Parse(FakeServer.Me), "login") ?? "", Name = Text(Parse(FakeServer.Me), "name") };

    public static IReadOnlyList<Repository> Repositories() =>
        Objects(Parse(FakeServer.Repositories)["repositories"])
            .Select(r => new Repository { Owner = Text(r, "owner") ?? "", Repo = Text(r, "repo") ?? "", Spoken = Strings(r["spoken"]) })
            .ToList();

    public static Item? Item(FakeServer server, string owner, string repo, int number)
    {
        if (!string.Equals(owner, FakeServer.Known.Owner, StringComparison.Ordinal) || !string.Equals(repo, FakeServer.Known.Repo, StringComparison.Ordinal) || number != FakeServer.Known.Number)
            return null;
        var item = Parse(server.Item);
        return new Item
        {
            Kind = Text(item, "kind") is "pullRequest" ? ItemKind.PullRequest : ItemKind.Issue,
            Title = Text(item, "title") ?? "", State = Text(item, "state"), Url = Text(item, "url"),
            Notes = Objects(item["notes"]).Select(n => new Note { Label = Text(n, "label") ?? "", Text = Text(n, "text") ?? "", Url = Text(n, "url") }).ToList(),
            Question = item["question"] is JsonObject q ? Question(q) : null,
            Sessions = [],
        };
    }

    /// <summary>Everything, whichever repositories are asked, as version 1's fake answers: Ollo keeps only the ones it asked for.</summary>
    public static Brief Brief() =>
        new()
        {
            Items = Objects(Parse(FakeServer.Brief)["items"])
                .Select(i => new BriefItem
                {
                    Kind = Enum.TryParse<BriefKind>(Text(i, "kind"), ignoreCase: true, out var kind) ? kind : BriefKind.Other,
                    Owner = Text(i, "owner") ?? "", Repo = Text(i, "repo") ?? "", Number = i["number"] is JsonValue n && n.TryGetValue<int>(out var number) ? number : null,
                    Title = Text(i, "title") ?? "", Why = Text(i, "why") ?? "", Url = Text(i, "url"), At = Text(i, "at"),
                })
                .ToList(),
            Errors = [],
        };

    public static IReadOnlyList<FilingOffer> Offers() =>
        Objects(Parse(FakeServer.Offers)["offers"])
            .Select(o => new FilingOffer
            {
                Kind = Text(o, "kind") is "action" ? FilingKind.Action : FilingKind.Decision, How = Text(o, "how") ?? "", Name = Text(o, "name") ?? "",
                Target = Text(o, "target") is "ref" ? FilingTarget.Ref : FilingTarget.Repository,
                Titled = Flag(o, "titled"), Quotes = Flag(o, "quotes"), MaxLength = o["maxLength"]?.GetValue<int>() ?? 0,
            })
            .ToList();

    public static AnswerResult Answer(FakeServer server) =>
        server.StaleAnswers
            ? new AnswerResult { Outcome = SendOutcome.Stale, Problem = new Problem { Code = "STALE", Message = "The question was answered meanwhile." } }
            : new AnswerResult { Outcome = SendOutcome.Answered };

    public static FileResult File(FakeServer server)
    {
        var filed = Parse(server.File());
        return new FileResult { Url = Text(filed, "url"), Title = Text(filed, "title") };
    }

    public static Problem NoSessions => new() { Code = "NO_SESSION", Message = "Live sessions are on version 1 here." };

    private static Question Question(JsonObject q) =>
        new()
        {
            Id = Text(q, "id") ?? "", Asker = Text(q, "asker") ?? "", Text = Text(q, "text") ?? "", Options = Options(q["options"]),
            Parts = Objects(q["parts"]).Select(p => new QuestionPart { Text = Text(p, "text") ?? "", Header = Text(p, "header"), MultiSelect = Flag(p, "multiSelect"), Options = Options(p["options"]) }).ToList(),
        };

    private static IReadOnlyList<Option> Options(JsonNode? list) =>
        Objects(list).Select(o => new Option { Label = Text(o, "label") ?? "", Description = Text(o, "description"), Recommended = Flag(o, "recommended") }).ToList();

    private static JsonObject Parse(string json) => JsonNode.Parse(json) as JsonObject ?? [];

    private static string? Text(JsonObject node, string field) => node[field] is JsonValue v && v.TryGetValue<string>(out var t) ? t : null;

    private static bool Flag(JsonObject node, string field) => node[field] is JsonValue v && v.TryGetValue<bool>(out var b) && b;

    private static IReadOnlyList<string> Strings(JsonNode? list) => (list as JsonArray ?? []).Select(s => s?.GetValue<string>()).OfType<string>().ToList();

    private static IEnumerable<JsonObject> Objects(JsonNode? list) => (list as JsonArray ?? []).OfType<JsonObject>();
}
