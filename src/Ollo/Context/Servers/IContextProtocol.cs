namespace Ollo.Context.Servers;

/// <summary>
/// One version of the context server protocol, as <see cref="ContextServer"/> speaks it: version 2 over GraphQL
/// (<see cref="GraphQL.GraphQLContextServer"/>, <c>{base}/ollo/graphql</c>) or version 1 over REST
/// (<see cref="RestContextServer"/>, <c>{base}/ollo/v1</c>). Discovery picks one (GraphQL first); everything above
/// <see cref="ContextServer"/> is the same either way.
/// </summary>
/// <remarks>
/// Each call is one request, sent as the person signed in (<paramref name="token"/>), and only when asked: the sign-in,
/// the tokens, the features and Keep-local stay with <see cref="ContextServer"/> and the routes above it. A refused sign-in
/// throws <see cref="ContextServerRefusedException"/> with status 401, so <see cref="ContextServer"/> renews the token
/// once and asks again; a question or a target that changed meanwhile, with status 409.
/// </remarks>
internal interface IContextProtocol
{
    /// <summary>Discovery: what the server says of itself. Needs no sign-in. Throws when it doesn't speak this version.</summary>
    Task<ContextServerAbout> About(CancellationToken ct);

    /// <summary>Who <paramref name="token"/> signs in as.</summary>
    Task<string?> Login(string token, CancellationToken ct);

    Task<IReadOnlyList<KnownRepository>> Repositories(string token, CancellationToken ct);

    /// <summary>What it knows of <paramref name="target"/>, its question only when <paramref name="questions"/>; null when it doesn't know it.</summary>
    Task<ContextFacet?> Look(IContextSource source, ContextRef target, bool questions, string token, CancellationToken ct);

    Task<IReadOnlyList<BriefItem>> Brief(IContextSource source, BriefAsk ask, string token, CancellationToken ct);

    /// <summary>Sends the answers the person pressed Send on; <paramref name="key"/> is made once per press.</summary>
    Task Answer(ContextQuestion question, IReadOnlyList<ContextAnswer> answers, string key, string token, CancellationToken ct);

    /// <summary>Every way it takes a meeting's work, each with its kind (<see cref="WorkKinds"/>).</summary>
    Task<IReadOnlyList<(string Kind, FilingOption Option)>> Offers(string token, CancellationToken ct);

    /// <summary>Files what the person pressed File on, as the page showed it; answers the link and the title it gave.</summary>
    Task<(string Url, string? Title)> File(WorkToFile work, FilingOption option, string key, string token, CancellationToken ct);
}
