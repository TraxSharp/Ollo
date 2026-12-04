using System.Net.Http.Json;
using System.Text.Json;
using Ollo.Context;
using Ollo.Live.Agenda;

namespace Ollo.Tests.IntegrationTests;

/// <summary>A card's live working sessions: shown with the card, joined, contributed to and left only when the person presses so.</summary>
[TestFixture]
public class WorkSessionRoutesTests
{
    private LiveHost? _host;
    private FakeRunner _runner = new();

    private LiveHost Host => _host ?? throw new InvalidOperationException("Not started.");

    [SetUp]
    public void Start()
    {
        _runner = new FakeRunner();
        _host = new LiveHost(source: _runner);
    }

    [TearDown]
    public async ValueTask Stop()
    {
        if (_host is not null)
            await _host.DisposeAsync().ConfigureAwait(false);
        _host = null;
    }

    [Test]
    public async Task ACardsSession_IsJoined_ContributedTo_AndLeft_OnlyAsPressed()
    {
        var (id, _) = await Host.Record().ConfigureAwait(false);
        var (_, added) = await Post($"/live/{id}/context", new { @ref = "acme/web#3" }).ConfigureAwait(false);
        var card = added.GetProperty("agenda").GetProperty("context")[0];
        var item = card.GetProperty("id").GetString();
        Assert.That(card.GetProperty("sessions")[0].GetProperty("joined").GetBoolean(), Is.False);
        Assert.That(card.GetProperty("sessions")[0].TryGetProperty("participant", out _), Is.False, "the participant id is never shown");
        Assert.That(_runner.Joined, Is.Empty, "nothing joined by itself");

        var (early, notJoined) = await Post($"/live/{id}/context/{item}/sessions/contribute", new { source = "fake", session = "s-7", kind = "comment", text = "x" }).ConfigureAwait(false);
        Assert.That((early, notJoined.GetProperty("problem").GetString()), Is.EqualTo((409, "NOT_JOINED")));

        var (joinStatus, joined) = await Post($"/live/{id}/context/{item}/sessions/join", new { source = "fake", session = "s-7" }).ConfigureAwait(false);
        Assert.That(joinStatus, Is.EqualTo(200), joined.ToString());
        var session = joined.GetProperty("agenda").GetProperty("context")[0].GetProperty("sessions")[0];
        Assert.That((session.GetProperty("joined").GetBoolean(), session.GetProperty("session").GetProperty("targets").GetArrayLength()), Is.EqualTo((true, 2)));

        var (badTarget, _) = await Post($"/live/{id}/context/{item}/sessions/contribute", new { source = "fake", session = "s-7", kind = "decision", targetType = "thread", targetId = "t-9", text = "x" }).ConfigureAwait(false);
        var (badOption, _) = await Post($"/live/{id}/context/{item}/sessions/contribute", new { source = "fake", session = "s-7", kind = "answer", targetType = "question", targetId = "q-1", options = new[] { "Cookie" } }).ConfigureAwait(false);
        var (closed, closedProblem) = await Post($"/live/{id}/context/{item}/sessions/contribute", new { source = "fake", session = "s-7", kind = "decision", targetType = "thread", targetId = "t-2", text = "x" }).ConfigureAwait(false);
        Assert.That((badTarget, badOption), Is.EqualTo((400, 400)));
        Assert.That((closed, closedProblem.GetProperty("problem").GetString()), Is.EqualTo((409, "NO_TARGET")));
        Assert.That(_runner.Sent, Is.Empty);

        var (sentStatus, sent) = await Post($"/live/{id}/context/{item}/sessions/contribute", new { source = "fake", session = "s-7", kind = "answer", targetType = "question", targetId = "q-1", options = new[] { "Session" } }).ConfigureAwait(false);
        Assert.That(sentStatus, Is.EqualTo(200), sent.ToString());
        Assert.That(_runner.Sent.Single(), Is.EqualTo(("s-7", "p-1", "answer", "q-1", "Session")));
        Assert.That(sent.GetProperty("agenda").GetProperty("context")[0].GetProperty("sessions")[0].GetProperty("sent")[0].GetString(), Is.EqualTo("https://tracker.example.com/s-7#1"));

        var (left, _) = await Post($"/live/{id}/context/{item}/sessions/leave", new { source = "fake", session = "s-7" }).ConfigureAwait(false);
        Assert.That((left, _runner.Left.Single()), Is.EqualTo((200, "p-1")));
    }

    [Test]
    public async Task AKeepLocalRecording_NeverJoinsOrReadsASession()
    {
        var project = await Host.CreateProject("Private").ConfigureAwait(false);
        await Host.Do("setKeepLocal", $"{{ key: \"{project}\", keepLocal: true }}", LiveHost.UserKey).ConfigureAwait(false);
        var (id, _) = await Host.Record().ConfigureAwait(false);
        await Host.Set(id, new { projectKey = project }).ConfigureAwait(false);
        var (_, added) = await Post($"/live/{id}/context", new { @ref = "acme/web#3" }).ConfigureAwait(false);
        var item = added.GetProperty("agenda").GetProperty("context")[0].GetProperty("id").GetString();

        var (status, problem) = await Post($"/live/{id}/context/{item}/sessions/join", new { source = "fake", session = "s-7" }).ConfigureAwait(false);

        Assert.That((status, problem.GetProperty("problem").GetString()), Is.EqualTo((409, "KEEPS_LOCAL")));
        Assert.That((_runner.Listed, _runner.Joined.Count), Is.EqualTo((0, 0)));
    }

    private async Task<(int Status, JsonElement Answer)> Post(string path, object body)
    {
        using var response = await Host.Client().PostAsJsonAsync(path, body).ConfigureAwait(false);
        var text = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
        using var doc = JsonDocument.Parse(text.Length == 0 ? "{}" : text);
        return ((int)response.StatusCode, doc.RootElement.Clone());
    }

    /// <summary>A source whose items have one review session, and that keeps what it was sent.</summary>
    private sealed class FakeRunner : IContextSource, IRunsSessions
    {
        public int Listed { get; private set; }

        public List<string> Joined { get; } = [];

        public List<string> Left { get; } = [];

        public List<(string Session, string Participant, string Kind, string? Target, string? Option)> Sent { get; } = [];

        public string Key => "fake";

        public string Name => "Fake tracker";

        public bool Configured => true;

        public Task<ContextSourceState> State(CancellationToken ct) => Task.FromResult(new ContextSourceState { Key = Key, Name = Name, Configured = true });

        public Task<IReadOnlyList<KnownRepository>> Repositories(CancellationToken ct) => Task.FromResult<IReadOnlyList<KnownRepository>>([new KnownRepository("acme", "web")]);

        public Task<ContextFacet> Look(ContextRef target, CancellationToken ct) =>
            Task.FromResult(new ContextFacet { Source = Key, SourceName = Name, Kind = "pullRequest", Title = "Fix the zip code", State = "Review" });

        public Task<IReadOnlyList<WorkSession>> Sessions(ContextRef target, CancellationToken ct)
        {
            Listed++;
            return Task.FromResult<IReadOnlyList<WorkSession>>([new WorkSession { Id = "s-7", Shape = "review", Name = "Review", Joinable = true }]);
        }

        public Task<WorkSession> Session(string id, CancellationToken ct) =>
            Task.FromResult(new WorkSession
            {
                Id = id, Shape = "review", Name = "Review", Joinable = true,
                Targets =
                [
                    new SessionTarget { Type = "question", Id = "q-1", Title = "Where should the zip code live?", Options = [new ContextOption("Session", Description: null, Recommended: true)] },
                    new SessionTarget { Type = "thread", Id = "t-2", Title = "src/a.ts:1", State = "resolved" },
                ],
            });

        public Task<string> Join(string id, string meeting, DateOnly date, CancellationToken ct)
        {
            Joined.Add(id);
            return Task.FromResult("p-1");
        }

        public Task Leave(string id, string participant, CancellationToken ct)
        {
            Left.Add(participant);
            return Task.CompletedTask;
        }

        public Task<string?> Contribute(string id, SessionContribution contribution, CancellationToken ct)
        {
            Sent.Add((id, contribution.Participant, contribution.Kind, contribution.TargetId, contribution.Options?.FirstOrDefault()));
            return Task.FromResult<string?>($"https://tracker.example.com/{id}#{Sent.Count.ToString(System.Globalization.CultureInfo.InvariantCulture)}");
        }
    }
}
