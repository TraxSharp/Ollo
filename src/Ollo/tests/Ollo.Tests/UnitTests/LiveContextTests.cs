using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Ollo.Audio;
using Ollo.Context;
using Ollo.Live;
using Ollo.Live.Agenda;

namespace Ollo.Tests.UnitTests;

/// <summary>
/// Context sources as add-ons: every configured source answers for the same reference, side by side on one card on the
/// live agenda; a source that isn't set up is never asked, and one that fails doesn't stop the others.
/// </summary>
[TestFixture]
public class LiveContextTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 3, 10, 0, 0, TimeSpan.Zero);
    private static readonly ContextRef Pr = new("acme", "WidgetShop", 238);

    [Test]
    public async Task EverySource_AddsItsFacet_ToOneCard()
    {
        var github = new FakeSource("github", "GitHub", facet: new ContextFacet { Source = "github", SourceName = "GitHub", Kind = "pullRequest", Title = "Fix the form", State = "OPEN" });
        var tracker = new FakeSource("server:tracker.example.org", "Tracker", facet: new ContextFacet
        {
            Source = "server:tracker.example.org", SourceName = "Tracker", State = "Review",
            Notes = [new ContextNote("Decided", "Keep the zip code in the session")],
        });
        var agenda = new LiveAgenda();

        var id = await LiveContext.Add(agenda, Sources(github, tracker), Pr, "PR 238 in WidgetShop", at: 12, CancellationToken.None);

        var item = agenda.View(t => t, Now, []).Context.Single();
        Assert.That(item.Id, Is.EqualTo(id));
        Assert.That(item.Status, Is.EqualTo(AgendaKinds.Found));
        Assert.That(item.Card?.Title, Is.EqualTo("Fix the form"), "the title is the first source's that has one");
        Assert.That(item.Card?.Facets.Select(f => f.Source), Is.EqualTo(new[] { "github", "server:tracker.example.org" }));
        Assert.That(item.Card?.Facets[1].Notes[0].Text, Is.EqualTo("Keep the zip code in the session"));
    }

    [Test]
    public async Task AReference_IsLookedUpOnceAMeeting_EvenAfterItIsDismissed()
    {
        var github = new FakeSource("github", "GitHub", facet: new ContextFacet { Source = "github", SourceName = "GitHub", Kind = "issue" });
        var sources = Sources(github);
        var agenda = new LiveAgenda();

        var id = await LiveContext.Add(agenda, sources, Pr, "", 1, CancellationToken.None);
        agenda.Judge(id ?? "", keep: false);
        var again = await LiveContext.Add(agenda, sources, Pr with { Owner = "Acme" }, "", 2, CancellationToken.None);

        Assert.That(again, Is.Null);
        Assert.That(github.Looks, Is.EqualTo(1));
        Assert.That(agenda.View(t => t, Now, []).Context, Is.Empty);
    }

    [Test]
    public async Task ASourceNotSetUp_IsNeverAsked_AndOneThatFails_IsShownAsFailed()
    {
        var off = new FakeSource("off", "Off", configured: false);
        var broken = new FakeSource("broken", "Broken", fails: true);
        var github = new FakeSource("github", "GitHub", facet: new ContextFacet { Source = "github", SourceName = "GitHub", Kind = "issue", Title = "T" });
        var agenda = new LiveAgenda();

        await LiveContext.Add(agenda, Sources(off, broken, github), Pr, "", 1, CancellationToken.None);

        var card = agenda.View(t => t, Now, []).Context.Single().Card;
        Assert.That(off.Looks, Is.Zero);
        Assert.That(card?.Facets.Select(f => (f.Source, f.Problem)), Is.EqualTo(new[] { ("broken", (string?)ContextProblems.Failed), ("github", null) }));
        Assert.That(card?.Found, Is.True);
    }

    [Test]
    public async Task NoSourceKnowsIt_ItIsMissing()
    {
        var github = new FakeSource("github", "GitHub", facet: null);
        var agenda = new LiveAgenda();

        await LiveContext.Add(agenda, Sources(github), Pr, "", 1, CancellationToken.None);

        Assert.That(agenda.View(t => t, Now, []).Context.Single().Status, Is.EqualTo(AgendaKinds.Missing));
    }

    [Test]
    public async Task TheRepositoriesOfEverySource_AndTheAliases_AreNames()
    {
        var github = new FakeSource("github", "GitHub", repositories: [new KnownRepository("acme", "WidgetShop")]);
        var tracker = new FakeSource("server:tracker.example.org", "Tracker", repositories: [new KnownRepository("acme", "Widgets") { Spoken = ["gadget shop"] }]);
        var options = new OlloOptions { Context = new ContextOptions { Aliases = "the app=TraxSharp/Ollo" } };

        var names = await Sources(options, github, tracker).Names(CancellationToken.None);

        string? Named(string said) => names.Longest(said.Split(' '), 0)?.Repository.Repository;
        Assert.That(Named("widget shop"), Is.EqualTo("acme/WidgetShop"));
        Assert.That(Named("widgets"), Is.EqualTo("acme/Widgets"));
        Assert.That(Named("gadget shop"), Is.EqualTo("acme/Widgets"), "a name the source says people use");
        Assert.That(Named("the app"), Is.EqualTo("TraxSharp/Ollo"));
    }

    private static ContextSources Sources(params IContextSource[] sources) => Sources(new OlloOptions(), sources);

    private static ContextSources Sources(OlloOptions options, params IContextSource[] sources) =>
        new(sources, Options.Create(options), TimeProvider.System, NullLogger<ContextSources>.Instance);

    private sealed class FakeSource(
        string key,
        string name,
        ContextFacet? facet = null,
        bool configured = true,
        bool fails = false,
        IReadOnlyList<KnownRepository>? repositories = null
    ) : IContextSource
    {
        public int Looks { get; private set; }

        public string Key => key;

        public string Name => name;

        public bool Configured => configured;

        public Task<ContextSourceState> State(CancellationToken ct) => Task.FromResult(new ContextSourceState { Key = key, Name = name, Configured = configured });

        public Task<IReadOnlyList<KnownRepository>> Repositories(CancellationToken ct) => Task.FromResult(repositories ?? []);

        public Task<ContextFacet> Look(ContextRef target, CancellationToken ct)
        {
            Looks++;
            if (fails)
                throw new HttpRequestException("down");
            return Task.FromResult(facet ?? ContextFacet.Missing(this, ContextProblems.NotFound));
        }
    }
}
