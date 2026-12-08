using System.Globalization;
using System.Net.Http.Headers;
using Trax.Client;

namespace Ollo.Context.Servers.GraphQL;

/// <summary>
/// Version 2 of the protocol: GraphQL at <c>{base}/ollo/graphql</c>, the schema Ollo owns (docs/ollo-context.graphql),
/// through the client <c>trax client --schema</c> wrote from it (<see cref="OlloContextClient"/>, from the documents in
/// <c>ops/</c>). It carries today's features: items and their questions, the brief, and filing. Live sessions stay on
/// version 1 for now (<see cref="RestContextServer"/>).
/// </summary>
/// <remarks>
/// It goes through <see cref="ContextServer"/>'s own handler (<see cref="ContextConnections"/>: its host only, the
/// address checked on every connection, no redirects), with the same 15 seconds and 4 MB as version 1. A mutation
/// carries the idempotency key Ollo made when the person pressed the button. A <c>problem</c> in an answer is the
/// server's refusal, shown in its words; a GraphQL error with no data is a server fault, and <c>UNAUTHENTICATED</c> asks
/// <see cref="ContextServer"/> to renew the sign-in.
/// </remarks>
internal sealed class GraphQLContextServer(HttpMessageHandler handler, Uri server, string host) : IContextProtocol
{
    /// <summary>Where version 2 lives under the server's address.</summary>
    public const string Root = "/ollo/graphql";

    /// <summary>The most of a server's message shown to a person.</summary>
    private const int MostMessage = 300;

    /// <summary>The largest answer read, as for version 1.</summary>
    private const long MostAnswer = 4 * 1024 * 1024;

    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(15);

    public Uri Endpoint { get; } = new(server.AbsoluteUri.TrimEnd('/') + Root);

    public async Task<ContextServerAbout> About(CancellationToken ct)
    {
        var about = Data(await Send(token: null, (c, t) => c.ServerAsync(t), ct).ConfigureAwait(false)).Server;
        if (about.Version < 2)
            throw new InvalidOperationException(string.Create(CultureInfo.InvariantCulture, $"It answers as version {about.Version} at {Root}, not 2."));
        return new ContextServerAbout(Words(about.Name) ?? host, about.Version, about.Features.Select(f => f.Trim()).Where(f => f.Length > 0).ToList());
    }

    public async Task<string?> Login(string token, CancellationToken ct) =>
        Words(Data(await Send(token, (c, t) => c.MeAsync(t), ct).ConfigureAwait(false)).Me.Login);

    public async Task<IReadOnlyList<KnownRepository>> Repositories(string token, CancellationToken ct) =>
        Data(await Send(token, (c, t) => c.RepositoriesAsync(t), ct).ConfigureAwait(false))
            .Repositories.Select(r => (Owner: Words(r.Owner), Repo: Words(r.Repo), r.Spoken))
            .Where(r => r.Owner is not null && r.Repo is not null)
            .Select(r => new KnownRepository(r.Owner ?? "", r.Repo ?? "") { Spoken = r.Spoken.Select(Words).OfType<string>().ToList() })
            .ToList();

    public async Task<ContextFacet?> Look(IContextSource source, ContextRef target, bool questions, string token, CancellationToken ct)
    {
        var variables = new ItemVariables { Owner = target.Owner, Repo = target.Repo, Number = target.Number };
        if (Data(await Send(token, (c, t) => c.ItemAsync(variables, t), ct).ConfigureAwait(false)).Item is not { } item)
            return null;
        return new ContextFacet
        {
            Source = source.Key, SourceName = source.Name, Kind = item.Kind == ItemKind.PullRequest ? "pullRequest" : "issue",
            Title = Words(item.Title), State = Words(item.State), Url = Words(item.Url),
            Notes = item.Notes
                .Select(n => (Label: Words(n.Label), Text: Words(n.Text), Url: Words(n.Url)))
                .Where(n => n.Label is not null && n.Text is not null)
                .Take(ContextServerJson.MostNotes)
                .Select(n => new ContextNote(n.Label ?? "", FilingText.Cut(n.Text ?? "", ContextServerJson.MostNote), n.Url))
                .ToList(),
            Question = questions ? Question(item.Question) : null,
        };
    }

    public async Task<IReadOnlyList<BriefItem>> Brief(IContextSource source, BriefAsk ask, string token, CancellationToken ct)
    {
        var named = ask.Repositories.Where(r => r.Split('/') is [{ Length: > 0 }, { Length: > 0 }]).ToList();
        var variables = named.Count == 0 ? new BriefVariables() : new BriefVariables { Repositories = named };
        var items = new List<BriefItem>();
        foreach (var item in Data(await Send(token, (c, t) => c.BriefAsync(variables, t), ct).ConfigureAwait(false)).Brief.Items)
        {
            var (owner, repo) = (Words(item.Owner), Words(item.Repo));
            var repository = owner is not null && repo is not null ? $"{owner}/{repo}" : null;
            if (!ask.Wants(repository))
                continue;
            items.Add(new BriefItem
            {
                Source = source.Key, SourceName = source.Name, Kind = Kind(item.Kind),
                Ref = owner is not null && repo is not null && item.Number is { } n and > 0 ? new ContextRef(owner, repo, n) : null,
                Title = Words(item.Title) ?? "", Why = Words(item.Why) ?? "", Url = Words(item.Url),
                At = DateTimeOffset.TryParse(item.At, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var at) ? at : null,
            });
        }
        return items;
    }

    public async Task Answer(ContextQuestion question, IReadOnlyList<ContextAnswer> answers, string key, string token, CancellationToken ct)
    {
        ContextServerJson.RequireEach(question, answers);
        var variables = new AnswerVariables
        {
            Input = new AnswerInput
            {
                IdempotencyKey = key, Question = question.Id,
                Answers = answers.Select(a => new PartAnswer { Selected = a.Selected.ToList(), Other = string.IsNullOrWhiteSpace(a.Other) ? null : a.Other.Trim() }).ToList(),
            },
        };
        var answered = Data(await Send(token, (c, t) => c.AnswerAsync(variables, t), ct).ConfigureAwait(false)).Answer;
        if (answered.Outcome == SendOutcome.Stale)
            throw new ContextServerRefusedException(Said(answered.Problem?.Message) ?? "It changed meanwhile.", status: 409, answered.Problem?.Code ?? "STALE");
        if (answered.Problem is not null || answered.Outcome != SendOutcome.Answered)
            throw Refused(answered.Problem?.Code, answered.Problem?.Message);
    }

    public async Task<IReadOnlyList<(string Kind, FilingOption Option)>> Offers(string token, CancellationToken ct) =>
        Data(await Send(token, (c, t) => c.FilingOffersAsync(t), ct).ConfigureAwait(false))
            .FilingOffers.Select(o => (Kind: o.Kind switch { FilingKind.Action => WorkKinds.Action, FilingKind.Decision => WorkKinds.Decision, _ => null }, How: Words(o.How), Name: Words(o.Name), Offer: o))
            .Where(o => o.Kind is not null && o.How is not null && o.Name is not null && o.Offer.Target is FilingTarget.Ref or FilingTarget.Repository)
            .Select(o => (o.Kind ?? "", new FilingOption(
                o.How ?? "", o.Name ?? "", OnRef: o.Offer.Target == FilingTarget.Ref, Titled: o.Offer.Titled, Quotes: o.Offer.Quotes, MaxLength: Math.Max(0, o.Offer.MaxLength))))
            .ToList();

    public async Task<(string Url, string? Title)> File(WorkToFile work, FilingOption option, string key, string token, CancellationToken ct)
    {
        var input = new FileInput
        {
            IdempotencyKey = key, How = option.How, Kind = string.Equals(work.Kind, WorkKinds.Action, StringComparison.Ordinal) ? FilingKind.Action : FilingKind.Decision,
            Text = FilingText.Body(work, option), Meeting = FilingText.Flat(work.Meeting), Date = FilingText.Day(work.Date),
        };
        // Exactly one of ref and repository, as the offer's target says; a title only for an offer that takes one.
        if (work.Target.Ref is { } at)
            input = input with { Ref = at.ToString() };
        else if (work.Target.Repository is { } repository)
            input = input with { Repository = repository.Repository };
        if (option.Titled)
            input = input with { Title = work.Title };
        var filed = Data(await Send(token, (c, t) => c.FileAsync(new FileVariables { Input = input }, t), ct).ConfigureAwait(false)).File;
        if (filed.Problem is { } problem)
            throw Refused(problem.Code, problem.Message);
        return (Words(filed.Url) ?? throw new ContextServerRefusedException($"{host}'s answer has no url."), Words(filed.Title));
    }

    // -- Small things ------------------------------------------------------------------------------------------------------

    /// <summary>
    /// Sends one document as <paramref name="token"/> (or no one, for discovery), through a client of its own over the
    /// shared handler, so no two requests share a header.
    /// </summary>
    private async Task<TraxAnswer<T>> Send<T>(string? token, Func<IOlloContextClient, CancellationToken, Task<TraxAnswer<T>>> send, CancellationToken ct)
    {
        using var http = new HttpClient(handler, disposeHandler: false) { Timeout = Wait };
        if (token is not null)
            http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var transport = new TraxHttpTransport(new TraxHttpTransportOptions
        {
            Http = http, Endpoint = Endpoint, MaxResponseSize = MostAnswer,
            // Plain HTTP only to this Mac or a private address: ContextConnections refused any other before this was made.
            AllowInsecureTransport = string.Equals(Endpoint.Scheme, Uri.UriSchemeHttp, StringComparison.Ordinal),
            // ContextConnections' handler follows none; a test's stands in for it.
            HandlerFollowsNoRedirects = true,
            // A context server registers no persisted documents: each goes as its text.
            ById = _ => false,
        });
        return await send(new OlloContextClient(new TraxClient(transport)), ct).ConfigureAwait(false);
    }

    /// <summary>An answer's data; throws as version 1 would for a refused sign-in, an unreachable server or a fault.</summary>
    private T Data<T>(TraxAnswer<T> answer)
    {
        if (answer.Failure is { } failure)
        {
            if (failure.Status == 401)
                throw new ContextServerRefusedException("Sign in again.", status: 401);
            throw new HttpRequestException($"{host}: {failure.Message}");
        }
        if (answer.Errors.FirstOrDefault(e => e.Code is "UNAUTHENTICATED") is { } refused)
            throw new ContextServerRefusedException(Said(refused.Message) ?? "Sign in again.", status: 401, refused.Code);
        if (answer.Errors.Count > 0 || answer.Data is not { } data)
            throw new ContextServerRefusedException($"{host} failed: {Said(answer.Message) ?? "no answer"}", status: 500, answer.Code);
        return data;
    }

    private ContextServerRefusedException Refused(string? code, string? message) =>
        new(Said(message) ?? $"{host} refused it{(code is null ? "" : $" ({code})")}.", status: 422, code);

    private static ContextQuestion? Question(ItemResultItemQuestion? q)
    {
        if (q is null || Words(q.Id) is not { } id)
            return null;
        var parts = q.Parts.Select(p => new ContextQuestionPart(Words(p.Text) ?? "", Words(p.Header), p.MultiSelect, Options(p.Options.Select(o => (o.Label, o.Description, o.Recommended))))).ToList();
        var text = Words(q.Text);
        if (parts.Count == 0 && text is null)
            return null;
        return new ContextQuestion
        {
            Id = id, Asker = Words(q.Asker),
            Text = text ?? string.Create(CultureInfo.InvariantCulture, $"{parts.Count} questions"),
            Options = parts.Count == 0 ? Options(q.Options.Select(o => (o.Label, o.Description, o.Recommended))) : [],
            Parts = parts,
        };
    }

    private static IReadOnlyList<ContextOption> Options(IEnumerable<(string Label, string? Description, bool Recommended)> options) =>
        options.Select(o => (Label: Words(o.Label), Description: Words(o.Description), o.Recommended))
            .Where(o => o.Label is not null)
            .Take(ContextServerJson.MostOptions)
            .Select(o => new ContextOption(o.Label ?? "", o.Description, o.Recommended))
            .ToList();

    private static string Kind(BriefKind kind) =>
        kind switch
        {
            BriefKind.Review => BriefKinds.Review,
            BriefKind.Changes => BriefKinds.Changes,
            BriefKind.Failing => BriefKinds.Failing,
            BriefKind.Question => BriefKinds.Question,
            BriefKind.Handoff => BriefKinds.Handoff,
            BriefKind.Assigned => BriefKinds.Assigned,
            _ => BriefKinds.Other,
        };

    /// <summary>The server's words, trimmed; null when there are none.</summary>
    private static string? Words(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();

    /// <summary>A server's message as a person reads it: on one line, cut at <see cref="MostMessage"/>.</summary>
    private static string? Said(string? message) => Words(message) is { } said ? FilingText.Cut(FilingText.Flat(said), MostMessage) : null;
}
