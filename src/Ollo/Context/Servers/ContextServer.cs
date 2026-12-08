using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Ollo.Context.Servers.GraphQL;

namespace Ollo.Context.Servers;

/// <summary>
/// A context server: any tracker that speaks Ollo's own protocol, at an address you set: version 2 over GraphQL
/// (docs/ollo-context.graphql, <see cref="GraphQLContextServer"/>), tried first, or version 1 over REST
/// (docs/context-servers.md, <see cref="RestContextServer"/>). It
/// says what it knows of an issue or pull request (its state and notes, in its own words), the repositories people may
/// name, and, when its discovery lists them, the question a person waits on about an item, which the meeting can answer
/// (<c>questions</c>, <see cref="IAnswersQuestions"/>), what waits on you there (<c>brief</c>, <see cref="IGivesBriefs"/>),
/// and the ways it takes a meeting's work (<c>filing</c>, <see cref="IFilesWork"/>).
/// </summary>
/// <remarks>
/// Ollo signs in with the device grant (RFC 8628): you allow it once in the browser (<see cref="StartSignIn"/>), and it
/// keeps the refresh token, owner-only in <c>&lt;DataRoot&gt;/connections/servers/&lt;host&gt;.json</c>, written before it
/// counts as signed in. Access tokens stay in memory and are renewed with it; neither is ever logged. Only references go
/// out (owner, repository, number), the repositories a brief is asked for, answers you send, and what you file (the text
/// you saw); never the transcript. Sign-in is OAuth over plain HTTP under <c>/ollo/v1</c> whichever version the server
/// speaks, and live sessions stay on version 1 until they move to GraphQL.
/// </remarks>
public sealed class ContextServer : IContextSource, IAnswersQuestions, IGivesBriefs, ISignsIn, IFilesWork, IRunsSessions, IDisposable
{
    /// <summary>The optional parts discovery may list.</summary>
    public const string Questions = "questions";

    public const string Filing = "filing";

    public const string Briefs = "brief";

    public const string SessionsFeature = "sessions";

    /// <summary>Ollo's <c>client_id</c> in every grant.</summary>
    public const string ClientId = "ollo";

    public const string DeviceGrant = "urn:ietf:params:oauth:grant-type:device_code";

    /// <summary>How long discovery's answer and the filing offers are kept.</summary>
    public static readonly TimeSpan AboutFor = TimeSpan.FromMinutes(15);

    public static readonly TimeSpan OffersFor = TimeSpan.FromMinutes(2);

    private const string RanOut = "The sign-in code ran out before it was allowed. Sign in again.";

    /// <summary>An access token this close to running out is renewed before it's used.</summary>
    private static readonly TimeSpan Margin = TimeSpan.FromMinutes(1);

    private readonly ContextServerClient? _client;
    private readonly RestContextServer? _rest;
    private readonly GraphQLContextServer? _graphql;
    private readonly HttpClient? _http;
    private readonly string? _problem;
    private readonly string _host;
    private readonly string _file;
    private readonly TimeProvider _clock;
    private readonly ILogger _log;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly CancellationTokenSource _stopping = new();
    private Kept? _kept;
    private (string Token, DateTimeOffset ExpiresAt)? _access;
    private Pending? _pending;
    private string? _lastProblem;
    private string? _aboutProblem;
    private bool _loaded;
    private (ContextServerAbout About, IContextProtocol Speaks, DateTimeOffset At)? _about;
    private (IReadOnlyList<(string Kind, FilingOption Option)> Offers, DateTimeOffset At)? _offers;

    public ContextServer(ContextServerOptions options, string dataRoot, TimeProvider clock, ILogger log, HttpMessageHandler? handler = null)
    {
        _clock = clock;
        _log = log;
        var url = options.Url.Trim();
        Uri? server = null;
        _problem = url.Length == 0 ? "No address." : ContextConnections.Problem(url, out server);
        _host = server?.Authority.ToLowerInvariant() ?? (url.Length == 0 ? "unset" : url.ToLowerInvariant());
        _file = Path.Combine(dataRoot, "connections", "servers", Safe(_host) + ".json");
        if (server is null)
            return;
        // One handler for both versions: every connection goes through its address check.
        handler ??= ContextConnections.For(server).Handler();
        _http = new HttpClient(handler, disposeHandler: true)
        {
            Timeout = TimeSpan.FromSeconds(15), MaxResponseContentBufferSize = 4 * 1024 * 1024,
        };
        _client = new ContextServerClient(_http, server);
        _rest = new RestContextServer(_client, _host);
        _graphql = new GraphQLContextServer(handler, server, _host);
    }

    /// <summary><c>server:</c> and its host, lower case, with the port when it isn't the scheme's: <c>server:tracker.example.org</c>.</summary>
    public string Key => "server:" + _host;

    /// <summary>The name discovery gives (<c>Tracker</c>); its host until it has answered.</summary>
    public string Name => _about?.About.Name ?? _host;

    /// <summary>Its address is set and Ollo is signed in to it (or has a refresh token on disk, read at first use).</summary>
    public bool Configured => _client is not null && (_kept is not null || (!_loaded && System.IO.File.Exists(_file)));

    public bool CanSignIn => _client is not null;

    /// <summary>Unless discovery has said it has no brief: then it isn't asked.</summary>
    public bool GivesBriefs => _about is not { } about || about.About.Has(Briefs);

    public async Task<ContextSourceState> State(CancellationToken ct)
    {
        await Load(ct).ConfigureAwait(false);
        var about = await About(ct).ConfigureAwait(false);
        var state = new ContextSourceState
        {
            Key = Key, Name = Name, Configured = Configured, Where = _client?.Address.Authority, SignedInAs = _kept?.Login, SignsIn = CanSignIn,
        };
        if (_client is null)
            return state with { Problem = $"{_problem} Set context servers in the Mac app's Settings → Connections (or Ollo:Context:Servers:N:Url)." };
        if (_pending is { } pending && pending.ExpiresAt > _clock.GetUtcNow())
            return state with { SigningIn = new ContextSignIn(pending.Link, pending.Code, pending.ExpiresAt), Problem = pending.Problem };
        if (about is null)
            return state with { Problem = _aboutProblem };
        if (_kept is null)
            return state with { Problem = _lastProblem ?? $"Not signed in: sign in to let Ollo read {Name} as you." };
        return state with { Problem = _lastProblem ?? _aboutProblem };
    }

    /// <summary>The protocol version discovery found (2: GraphQL, 1: REST); null until it has answered.</summary>
    public int? Version => _about?.About.Version;

    // -- Discovery -------------------------------------------------------------------------------------------------------

    /// <summary>
    /// What the server says of itself, and so which version Ollo speaks to it: GraphQL's <c>server</c> first, then REST's
    /// <c>GET /ollo/v1</c>. Kept <see cref="AboutFor"/>; the last answer (or null) when neither answers.
    /// </summary>
    private async Task<ContextServerAbout?> About(CancellationToken ct) => (await Discover(ct).ConfigureAwait(false))?.About;

    private async Task<(ContextServerAbout About, IContextProtocol Speaks)?> Discover(CancellationToken ct)
    {
        if (_rest is null || _graphql is null)
            return null;
        if (_about is { } kept && _clock.GetUtcNow() - kept.At < AboutFor)
            return (kept.About, kept.Speaks);
        try
        {
            IContextProtocol speaks = _graphql;
            ContextServerAbout about;
            try
            {
                about = await _graphql.About(ct).ConfigureAwait(false);
            }
            catch (Exception e) when (NoAnswer(e, ct))
            {
                _log.LogDebug("{Server} doesn't speak version 2 at {Path}: {Reason}", _host, GraphQLContextServer.Root, e.Message);
                speaks = _rest;
                about = await _rest.About(ct).ConfigureAwait(false);
            }
            _about = (about, speaks, _clock.GetUtcNow());
            _aboutProblem = null;
            return (about, speaks);
        }
        catch (Exception e) when (NoAnswer(e, ct))
        {
            _log.LogWarning("{Server} didn't answer as a context server: {Reason}", _host, e.Message);
            _aboutProblem = $"{_host} didn't answer as a context server: {e.Message}";
            return _about is { } last ? (last.About, last.Speaks) : null;
        }
    }

    private static bool NoAnswer(Exception e, CancellationToken ct) =>
        e is HttpRequestException or InvalidOperationException || (e is TaskCanceledException && !ct.IsCancellationRequested);

    /// <summary>The version discovery chose; version 1 when it hasn't answered yet.</summary>
    private async Task<IContextProtocol> Speaks(CancellationToken ct) =>
        (await Discover(ct).ConfigureAwait(false))?.Speaks ?? _rest ?? throw new ContextServerRefusedException("No address for this context server.", status: 401);

    private async Task<bool> Has(string feature, CancellationToken ct) => (await About(ct).ConfigureAwait(false))?.Has(feature) == true;

    // -- Signing in --------------------------------------------------------------------------------------------------------

    /// <summary>
    /// Asks the server for a device sign-in you allow in the browser: its link and code show in <see cref="State"/>, and
    /// Ollo asks for the tokens (no faster than it says) until you have allowed it, turned it down, or the code runs out.
    /// </summary>
    public async Task StartSignIn(CancellationToken ct)
    {
        var client = _client ?? throw new InvalidOperationException("No address for this context server.");
        var started = await client.Send(HttpMethod.Post, "/device", new { client_id = ClientId }, token: null, ct).ConfigureAwait(false);
        var link = Need(started, "verification_uri_complete", optional: true) ?? Need(started, "verification_uri");
        if (!Uri.TryCreate(link, UriKind.Absolute, out var page) || page.Scheme is not ("https" or "http"))
            throw new ContextServerRefusedException($"{Name}'s sign-in page isn't a web address.");
        var pending = new Pending(
            link,
            Need(started, "user_code"),
            Need(started, "device_code"),
            Math.Max(1, ContextServerJson.Number(started, "interval") ?? 5),
            _clock.GetUtcNow().AddSeconds(Math.Max(1, ContextServerJson.Number(started, "expires_in") ?? 600))
        );
        _pending = pending;
        _lastProblem = null;
        _ = Task.Run(() => Poll(client, pending, _stopping.Token), CancellationToken.None);
    }

    /// <summary>RFC 8628's polling: every <c>interval</c> seconds, 5 more after each <c>slow_down</c>, until it ends.</summary>
    private async Task Poll(ContextServerClient client, Pending pending, CancellationToken ct)
    {
        var wait = TimeSpan.FromSeconds(pending.Interval);
        try
        {
            while (!ct.IsCancellationRequested && ReferenceEquals(_pending, pending) && _clock.GetUtcNow() < pending.ExpiresAt)
            {
                await Task.Delay(wait, _clock, ct).ConfigureAwait(false);
                JsonObject tokens;
                try
                {
                    tokens = await client.Send(HttpMethod.Post, "/token", new { grant_type = DeviceGrant, device_code = pending.Device, client_id = ClientId }, token: null, ct).ConfigureAwait(false);
                }
                catch (ContextServerRefusedException e) when (e.Code is "authorization_pending")
                {
                    continue;
                }
                catch (ContextServerRefusedException e) when (e.Code is "slow_down")
                {
                    wait += TimeSpan.FromSeconds(5);
                    continue;
                }
                catch (ContextServerRefusedException e) when (e.Code is "expired_token" or "access_denied")
                {
                    End(pending, e.Code is "access_denied" ? "The sign-in was turned down. Sign in again to allow it." : RanOut);
                    return;
                }
                await Keep(client, pending, tokens, ct).ConfigureAwait(false);
                return;
            }
            End(pending, RanOut);
        }
        catch (Exception e) when (e is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            _log.LogWarning("Signing in to {Server} failed: {Reason}", _host, e.Message);
            if (ReferenceEquals(_pending, pending))
                _pending = pending with { Problem = e.Message };
        }
    }

    private void End(Pending pending, string problem)
    {
        if (!ReferenceEquals(_pending, pending))
            return;
        _pending = null;
        _lastProblem = problem;
    }

    /// <summary>
    /// Allowed: asks who it signs in as, then keeps the refresh token owner-only on disk, and only then counts as signed
    /// in (a restart just then would be too).
    /// </summary>
    private async Task Keep(ContextServerClient client, Pending pending, JsonObject tokens, CancellationToken ct)
    {
        var (access, refresh, expires) = Tokens(tokens, previous: null);
        string? login = null;
        try
        {
            login = await (await Speaks(ct).ConfigureAwait(false)).Login(access, ct).ConfigureAwait(false);
        }
        catch (Exception e) when (e is HttpRequestException or InvalidOperationException)
        {
            _log.LogWarning("{Server} didn't say who Ollo signed in as: {Reason}", _host, e.Message);
        }
        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            if (!ReferenceEquals(_pending, pending))
                return;
            var kept = new Kept(client.Address.AbsoluteUri, refresh, login);
            // On disk first: Ollo counts as signed in only once a restart would be too.
            await Write(_file, kept, ct).ConfigureAwait(false);
            _kept = kept;
            _access = (access, expires);
            _lastProblem = null;
            _loaded = true;
            _offers = null;
            _pending = null;
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>Forgets the tokens here and deletes the refresh token's file, and asks the server to revoke it (a failure there is only logged).</summary>
    public async Task SignOut(CancellationToken ct)
    {
        await Load(ct).ConfigureAwait(false);
        Kept? was;
        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            was = _kept;
            _pending = null;
            _kept = null;
            _access = null;
            _loaded = true;
            _lastProblem = null;
            _offers = null;
            if (System.IO.File.Exists(_file))
                System.IO.File.Delete(_file);
        }
        finally
        {
            _gate.Release();
        }
        if (was is null || _client is null)
            return;
        try
        {
            await _client.Send(HttpMethod.Post, "/revoke", new { token = was.RefreshToken }, token: null, ct).ConfigureAwait(false);
        }
        catch (Exception e) when (e is HttpRequestException or InvalidOperationException || (e is TaskCanceledException && !ct.IsCancellationRequested))
        {
            _log.LogWarning("{Server} didn't revoke Ollo's sign-in; it is forgotten here anyway: {Reason}", _host, e.Message);
        }
    }

    /// <summary>
    /// An access token that's good for a while yet: the one held (unless it is <paramref name="refused"/>), or a fresh
    /// one from the refresh token. A refresh token the server no longer takes signs Ollo out.
    /// </summary>
    private async Task<string> Access(string? refused, CancellationToken ct)
    {
        var client = _client ?? throw new ContextServerRefusedException("No address for this context server.", status: 401);
        await Load(ct).ConfigureAwait(false);
        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            if (_access is { } held && !string.Equals(held.Token, refused, StringComparison.Ordinal) && held.ExpiresAt - Margin > _clock.GetUtcNow())
                return held.Token;
            if (_kept is not { } kept)
                throw new ContextServerRefusedException("Not signed in.", status: 401);
            JsonObject answer;
            try
            {
                answer = await client.Send(HttpMethod.Post, "/token", new { grant_type = "refresh_token", refresh_token = kept.RefreshToken, client_id = ClientId }, token: null, ct).ConfigureAwait(false);
            }
            catch (ContextServerRefusedException e) when (e.Code is "invalid_grant" || e.Status == 401)
            {
                // Revoked, lapsed, or the person may no longer use it: sign in again from Settings.
                _log.LogWarning("{Server} no longer takes Ollo's sign-in: {Reason}", _host, e.Message);
                _kept = null;
                _access = null;
                _offers = null;
                _lastProblem = $"{Name} signed Ollo out ({e.Message}). Sign in again.";
                if (System.IO.File.Exists(_file))
                    System.IO.File.Delete(_file);
                throw new ContextServerRefusedException(e.Message, status: 401, e.Code);
            }
            var (access, refresh, expires) = Tokens(answer, kept.RefreshToken);
            if (!string.Equals(refresh, kept.RefreshToken, StringComparison.Ordinal))
            {
                var renewed = kept with { RefreshToken = refresh };
                await Write(_file, renewed, ct).ConfigureAwait(false);
                _kept = renewed;
            }
            _access = (access, expires);
            return access;
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>
    /// Sends a request as the signed-in person; refused (401), it renews the token once and tries again (a mutation with
    /// the same idempotency key, made before the first try).
    /// </summary>
    private async Task<T> AsYou<T>(Func<string, Task<T>> send, CancellationToken ct)
    {
        var token = await Access(refused: null, ct).ConfigureAwait(false);
        T answer;
        try
        {
            answer = await send(token).ConfigureAwait(false);
        }
        catch (ContextServerRefusedException e) when (e.SignIn)
        {
            var fresh = await Access(refused: token, ct).ConfigureAwait(false);
            try
            {
                answer = await send(fresh).ConfigureAwait(false);
            }
            catch (ContextServerRefusedException again) when (again.SignIn)
            {
                _lastProblem = $"{Name} refused Ollo's sign-in ({again.Message}). Sign in again.";
                throw;
            }
        }
        _lastProblem = null;
        return answer;
    }

    // -- Reading -----------------------------------------------------------------------------------------------------------

    public async Task<IReadOnlyList<KnownRepository>> Repositories(CancellationToken ct)
    {
        if (!Configured)
            return [];
        var speaks = await Speaks(ct).ConfigureAwait(false);
        return await AsYou(token => speaks.Repositories(token, ct), ct).ConfigureAwait(false);
    }

    public async Task<ContextFacet> Look(ContextRef target, CancellationToken ct)
    {
        if (!Configured)
            return ContextFacet.Missing(this, ContextProblems.SignIn);
        var speaks = await Speaks(ct).ConfigureAwait(false);
        var questions = await Has(Questions, ct).ConfigureAwait(false);
        try
        {
            return await AsYou(token => speaks.Look(this, target, questions, token, ct), ct).ConfigureAwait(false)
                ?? ContextFacet.Missing(this, ContextProblems.NotFound);
        }
        catch (ContextServerRefusedException e) when (e.SignIn)
        {
            return ContextFacet.Missing(this, ContextProblems.SignIn);
        }
    }

    /// <summary>What waits on you there, only the repositories asked; none without its <c>brief</c> or a sign-in.</summary>
    public async Task<IReadOnlyList<BriefItem>> Brief(BriefAsk ask, CancellationToken ct)
    {
        if (!Configured || !await Has(Briefs, ct).ConfigureAwait(false))
            return [];
        var speaks = await Speaks(ct).ConfigureAwait(false);
        return await AsYou(token => speaks.Brief(this, ask, token, ct), ct).ConfigureAwait(false);
    }

    /// <summary>Sends the answers you pressed Send on; a question that changed or was answered meanwhile (409) is refused.</summary>
    public async Task Answer(ContextQuestion question, IReadOnlyList<ContextAnswer> answers, CancellationToken ct)
    {
        if (!await Has(Questions, ct).ConfigureAwait(false))
            throw new InvalidOperationException($"{Name} doesn't take answers.");
        var speaks = await Speaks(ct).ConfigureAwait(false);
        // One key per press: a retry after a renewed sign-in sends the same one.
        var key = Guid.NewGuid().ToString();
        try
        {
            await AsYou(async token =>
            {
                await speaks.Answer(question, answers, key, token, ct).ConfigureAwait(false);
                return true;
            }, ct).ConfigureAwait(false);
        }
        catch (ContextServerRefusedException e) when (e.Status == 409)
        {
            throw new ContextServerRefusedException("The question changed or was answered meanwhile: it's shown as it is now.", e.Status, e.Code);
        }
    }

    // -- Filing a meeting's work ---------------------------------------------------------------------------------------------

    /// <summary>Its offers for <paramref name="kind"/> (kept <see cref="OffersFor"/>); none without its <c>filing</c>.</summary>
    public async Task<IReadOnlyList<FilingOption>> Offers(string kind, CancellationToken ct)
    {
        if (!Configured || !await Has(Filing, ct).ConfigureAwait(false))
            return [];
        if (_offers is not { } kept || _clock.GetUtcNow() - kept.At >= OffersFor)
        {
            var speaks = await Speaks(ct).ConfigureAwait(false);
            kept = (await AsYou(token => speaks.Offers(token, ct), ct).ConfigureAwait(false), _clock.GetUtcNow());
            _offers = kept;
        }
        return kept.Offers.Where(o => string.Equals(o.Kind, kind, StringComparison.Ordinal)).Select(o => o.Option).ToList();
    }

    /// <summary>Files <paramref name="work"/> as its offer says, with the text the page showed, when you pressed File.</summary>
    public async Task<FiledWork> File(WorkToFile work, CancellationToken ct)
    {
        var option = (await Offers(work.Kind, ct).ConfigureAwait(false)).FirstOrDefault(o => string.Equals(o.How, work.How, StringComparison.Ordinal))
            ?? throw new InvalidOperationException($"{Name} doesn't take that now.");
        var speaks = await Speaks(ct).ConfigureAwait(false);
        var key = Guid.NewGuid().ToString();
        var (url, title) = await AsYou(token => speaks.File(work, option, key, token, ct), ct).ConfigureAwait(false);
        return new FiledWork
        {
            Url = url, Title = title ?? (work.Title.Length > 0 ? work.Title : option.Name),
            Source = Key, SourceName = Name, How = work.How, Target = work.Target.ToString(),
        };
    }

    // -- Live sessions (version 1 only, until they move to GraphQL) -------------------------------------------------------

    /// <summary>The live sessions on an item (<c>GET /items/…/sessions</c>); none without its <c>sessions</c> or a sign-in.</summary>
    public async Task<IReadOnlyList<WorkSession>> Sessions(ContextRef target, CancellationToken ct)
    {
        if (!Configured || !await Has(SessionsFeature, ct).ConfigureAwait(false))
            return [];
        var rest = await Sessioned(ct).ConfigureAwait(false);
        return await AsYou(token => rest.Sessions(target, token, ct), ct).ConfigureAwait(false);
    }

    public async Task<WorkSession> Session(string id, CancellationToken ct)
    {
        var rest = await Sessioned(ct).ConfigureAwait(false);
        return await AsYou(token => rest.Session(id, token, ct), ct).ConfigureAwait(false);
    }

    public async Task<string> Join(string id, string meeting, DateOnly date, CancellationToken ct)
    {
        var rest = await Sessioned(ct).ConfigureAwait(false);
        return await AsYou(token => rest.Join(id, meeting, date, token, ct), ct).ConfigureAwait(false);
    }

    public async Task Leave(string id, string participant, CancellationToken ct)
    {
        var rest = await Sessioned(ct).ConfigureAwait(false);
        await AsYou(async token =>
        {
            await rest.Leave(id, participant, token, ct).ConfigureAwait(false);
            return true;
        }, ct).ConfigureAwait(false);
    }

    public async Task<string?> Contribute(string id, SessionContribution contribution, CancellationToken ct)
    {
        var rest = await Sessioned(ct).ConfigureAwait(false);
        try
        {
            return await AsYou(token => rest.Contribute(id, contribution, token, ct), ct).ConfigureAwait(false);
        }
        catch (ContextServerRefusedException e) when (e.Status == 409)
        {
            throw new ContextServerRefusedException("What it was about was closed or changed meanwhile: the session is shown as it is now.", e.Status, e.Code);
        }
    }

    /// <summary>
    /// Version 1's client, for a server whose discovery (either version's) lists <c>sessions</c>: a server keeps
    /// <c>/ollo/v1</c>'s sessions until a release of Ollo speaks them over GraphQL (docs/context-servers-graphql.md).
    /// </summary>
    private async Task<RestContextServer> Sessioned(CancellationToken ct)
    {
        if (_rest is null || !await Has(SessionsFeature, ct).ConfigureAwait(false))
            throw new InvalidOperationException($"{Name} has no live sessions.");
        return _rest;
    }

    // -- Small things ------------------------------------------------------------------------------------------------------

    /// <summary>A token answer's access token, refresh token (or the one held, when it sends none) and when the access token runs out.</summary>
    private (string Access, string Refresh, DateTimeOffset ExpiresAt) Tokens(JsonObject answer, string? previous) =>
        (
            Need(answer, "access_token"),
            Need(answer, "refresh_token", optional: previous is not null) ?? previous ?? "",
            _clock.GetUtcNow().AddSeconds(Math.Max(1, ContextServerJson.Number(answer, "expires_in") ?? 3600))
        );

    private string Need(JsonObject node, string field) =>
        Need(node, field, optional: false) ?? "";

    private string? Need(JsonObject node, string field, bool optional) =>
        ContextServerJson.Text(node, field) ?? (optional ? null : throw new ContextServerRefusedException($"{Name}'s answer has no {field}."));

    /// <summary>A host as a file name: letters, digits, dots and dashes; anything else (a port's colon) as <c>_</c>.</summary>
    internal static string Safe(string host)
    {
        var safe = new StringBuilder(host.Length);
        foreach (var c in host)
            safe.Append(char.IsAsciiLetterOrDigit(c) || c is '.' or '-' ? char.ToLowerInvariant(c) : '_');
        return safe.ToString();
    }

    /// <summary>Reads the refresh token kept on disk, once.</summary>
    private async Task Load(CancellationToken ct)
    {
        if (_loaded || _client is null)
            return;
        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            if (!_loaded)
                _kept ??= await Read(_file, _client.Address, ct).ConfigureAwait(false);
            _loaded = true;
        }
        finally
        {
            _gate.Release();
        }
    }

    private static async Task<Kept?> Read(string file, Uri server, CancellationToken ct)
    {
        try
        {
            if (!System.IO.File.Exists(file))
                return null;
            var stream = System.IO.File.OpenRead(file);
            Kept? kept;
            await using (stream.ConfigureAwait(false))
                kept = await JsonSerializer.DeserializeAsync<Kept>(stream, cancellationToken: ct).ConfigureAwait(false);
            // A token is for the server it came from: another address on the same host signs in afresh.
            return kept is { RefreshToken.Length: > 0 } && string.Equals(kept.Server, server.AbsoluteUri, StringComparison.OrdinalIgnoreCase) ? kept : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>
    /// Writes owner-only (0600) to a file beside it, then moves it in place: a write stopped half way leaves the old file
    /// (or none), never half of one.
    /// </summary>
    private static async Task Write(string file, Kept kept, CancellationToken ct)
    {
        var folder = Path.GetDirectoryName(file) ?? ".";
        if (OperatingSystem.IsWindows())
            Directory.CreateDirectory(folder);
        else
            Directory.CreateDirectory(folder, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        var temporary = file + ".new";
        System.IO.File.Delete(temporary);
        try
        {
            var options = new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write };
            if (!OperatingSystem.IsWindows())
                options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
            var stream = new FileStream(temporary, options);
            await using (stream.ConfigureAwait(false))
                await JsonSerializer.SerializeAsync(stream, kept, cancellationToken: ct).ConfigureAwait(false);
            System.IO.File.Move(temporary, file, overwrite: true);
        }
        catch
        {
            System.IO.File.Delete(temporary);
            throw;
        }
    }

    public void Dispose()
    {
        _stopping.Cancel();
        _stopping.Dispose();
        _http?.Dispose();
        _gate.Dispose();
    }

    /// <summary>What stays on disk: the server it's for, the refresh token, and whom it signs in as.</summary>
    internal sealed record Kept(string Server, string RefreshToken, string? Login);

    private sealed record Pending(string Link, string Code, string Device, int Interval, DateTimeOffset ExpiresAt, string? Problem = null);
}
