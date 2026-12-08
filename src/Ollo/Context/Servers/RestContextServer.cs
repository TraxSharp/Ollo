using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;

namespace Ollo.Context.Servers;

/// <summary>
/// Version 1 of the protocol: JSON under <c>{base}/ollo/v1</c> (docs/context-servers.md). Ollo keeps it for servers that
/// speak only REST, and for live sessions until they move to GraphQL. Sign-in (<c>/device</c>, <c>/token</c>,
/// <c>/revoke</c>) is <see cref="ContextServer"/>'s, over the same <see cref="ContextServerClient"/>, whichever version
/// it speaks.
/// </summary>
internal sealed class RestContextServer(ContextServerClient client, string host) : IContextProtocol
{
    public async Task<ContextServerAbout> About(CancellationToken ct) =>
        ContextServerJson.About(await client.Send(HttpMethod.Get, "", body: null, token: null, ct).ConfigureAwait(false), host);

    public async Task<string?> Login(string token, CancellationToken ct) =>
        ContextServerJson.Text(await client.Send(HttpMethod.Get, "/me", body: null, token, ct).ConfigureAwait(false), "login");

    public async Task<IReadOnlyList<KnownRepository>> Repositories(string token, CancellationToken ct) =>
        ContextServerJson.Repositories(await client.Send(HttpMethod.Get, "/repositories", body: null, token, ct).ConfigureAwait(false));

    public async Task<ContextFacet?> Look(IContextSource source, ContextRef target, bool questions, string token, CancellationToken ct)
    {
        try
        {
            var item = await client.Send(HttpMethod.Get, ItemPath(target), body: null, token, ct).ConfigureAwait(false);
            return ContextServerJson.Facet(source, item, questions);
        }
        catch (ContextServerRefusedException e) when (e.Status == 404)
        {
            return null;
        }
    }

    /// <summary><c>GET /brief</c>, with a <c>repo=</c> for each repository asked.</summary>
    public async Task<IReadOnlyList<BriefItem>> Brief(IContextSource source, BriefAsk ask, string token, CancellationToken ct)
    {
        var query = new StringBuilder("/brief");
        foreach (var repository in ask.Repositories)
            if (repository.Split('/') is [var owner, var repo])
                query.Append(query.Length == "/brief".Length ? '?' : '&').Append("repo=").Append(Uri.EscapeDataString(owner)).Append('/').Append(Uri.EscapeDataString(repo));
        return ContextServerJson.Brief(source, await client.Send(HttpMethod.Get, query.ToString(), body: null, token, ct).ConfigureAwait(false), ask);
    }

    /// <summary><c>POST /answers</c>. Version 1 has no idempotency key: <paramref name="key"/> isn't sent.</summary>
    public Task Answer(ContextQuestion question, IReadOnlyList<ContextAnswer> answers, string key, string token, CancellationToken ct) =>
        client.Send(HttpMethod.Post, "/answers", ContextServerJson.AnswerBody(question, answers), token, ct);

    public async Task<IReadOnlyList<(string Kind, FilingOption Option)>> Offers(string token, CancellationToken ct) =>
        ContextServerJson.Offers(await client.Send(HttpMethod.Get, "/filing", body: null, token, ct).ConfigureAwait(false));

    /// <summary><c>POST /filing</c>. Version 1 has no idempotency key: <paramref name="key"/> isn't sent.</summary>
    public async Task<(string Url, string? Title)> File(WorkToFile work, FilingOption option, string key, string token, CancellationToken ct)
    {
        var filed = await client.Send(HttpMethod.Post, "/filing", ContextServerJson.FilingBody(work, option), token, ct).ConfigureAwait(false);
        return (ContextServerJson.Text(filed, "url") ?? throw new ContextServerRefusedException($"{host}'s answer has no url."), ContextServerJson.Text(filed, "title"));
    }

    // -- Live sessions: REST only, until they move to GraphQL (docs/context-servers-graphql.md, step 3) -----------------

    /// <summary><c>GET /items/…/sessions</c>.</summary>
    public async Task<IReadOnlyList<WorkSession>> Sessions(ContextRef target, string token, CancellationToken ct) =>
        ContextServerJson.Sessions(await client.Send(HttpMethod.Get, ItemPath(target) + "/sessions", body: null, token, ct).ConfigureAwait(false));

    public async Task<WorkSession> Session(string id, string token, CancellationToken ct) =>
        ContextServerJson.Session(await client.Send(HttpMethod.Get, "/sessions/" + Uri.EscapeDataString(id), body: null, token, ct).ConfigureAwait(false))
            ?? throw new ContextServerRefusedException($"{host}'s session has no id or name.");

    public async Task<string> Join(string id, string meeting, DateOnly date, string token, CancellationToken ct)
    {
        var joined = await client.Send(HttpMethod.Post, $"/sessions/{Uri.EscapeDataString(id)}/join",
            new { meeting, date = date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) }, token, ct).ConfigureAwait(false);
        return ContextServerJson.Text(joined, "participant") ?? throw new ContextServerRefusedException($"{host}'s answer has no participant.");
    }

    public Task Leave(string id, string participant, string token, CancellationToken ct) =>
        client.Send(HttpMethod.Post, $"/sessions/{Uri.EscapeDataString(id)}/leave", new { participant }, token, ct);

    public async Task<string?> Contribute(string id, SessionContribution contribution, string token, CancellationToken ct)
    {
        var sent = await client.Send(HttpMethod.Post, $"/sessions/{Uri.EscapeDataString(id)}/contributions", ContextServerJson.ContributionBody(contribution), token, ct).ConfigureAwait(false);
        return ContextServerJson.Text(sent, "url");
    }

    private static string ItemPath(ContextRef target) =>
        string.Create(CultureInfo.InvariantCulture, $"/items/{Uri.EscapeDataString(target.Owner)}/{Uri.EscapeDataString(target.Repo)}/{target.Number}");
}
