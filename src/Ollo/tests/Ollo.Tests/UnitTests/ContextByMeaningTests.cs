using Ollo.Audio;
using Ollo.Context;
using Ollo.Live;
using Ollo.Live.Agenda;

namespace Ollo.Tests.UnitTests;

/// <summary>An issue or pull request recognised from what people mean, by its title's words: a suggestion, never a look-up.</summary>
[TestFixture]
public class ContextByMeaningTests
{
    private static readonly BriefItem ZipCode = Item(238, "Fix the zip code lookup on checkout", "checks failing");
    private static readonly BriefItem SignUp = Item(12, "Sign-up form validation", "kim asked for your review");
    private static readonly BriefItem Billing = Item(40, "Billing export to CSV", "assigned to you");

    [TestCase("so the zip code lookup is still broken on checkout?", 238, TestName = "Most of a title's words said: it's meant")]
    [TestCase("Did you look at Kim's sign-up PR yet?", 12, TestName = "The person it's about, a kind word and part of its title: it's meant")]
    public void WhatIsMeant_IsFound(string said, int number)
    {
        Assert.That(ContextByMeaning.Match(said, [ZipCode, SignUp, Billing]).Select(i => i.Ref?.Number), Is.EqualTo(new[] { number }));
    }

    [TestCase("we should fix the code", TestName = "Common words of a title aren't enough")]
    [TestCase("Kim said the form looks fine", TestName = "A name and a word, without a kind word, aren't enough")]
    [TestCase("the zip is fine", TestName = "One word of a long title isn't enough")]
    public void WhatIsNotMeant_IsNotFound(string said)
    {
        Assert.That(ContextByMeaning.Match(said, [ZipCode, SignUp, Billing]), Is.Empty);
    }

    [Test]
    public async Task ASuggestedCard_IsNotLookedUp_UntilConfirmed_AndIsNotInTheMeetingSoFar()
    {
        var agenda = new LiveAgenda();
        agenda.SetWaiting(project: null, new ContextBrief { Sources = ["github"], Problems = [], Items = [ZipCode] });
        var looks = 0;
        var sources = new ContextSources([new CountingSource(() => looks++)], Microsoft.Extensions.Options.Options.Create(new OlloOptions()), TimeProvider.System,
            Microsoft.Extensions.Logging.Abstractions.NullLogger<ContextSources>.Instance);

        var id = LiveContext.Suggest(agenda, ZipCode, "the zip code lookup is broken", at: 30) ?? "";

        Assert.That(agenda.Unnamed(), Is.Empty, "suggested once");
        Assert.That(looks, Is.Zero);
        Assert.That(agenda.SoFar(gist: null) ?? "", Does.Not.Contain("#238"));
        Assert.That(agenda.View(t => t, DateTimeOffset.UnixEpoch, []).Waiting.Single().Discussed, Is.False, "not discussed until confirmed");

        Assert.That(await LiveContext.Confirm(agenda, sources, id, ZipCode.Ref ?? throw new AssertionException("no ref"), CancellationToken.None), Is.True);
        Assert.That(looks, Is.EqualTo(1));
        Assert.That(agenda.View(t => t, DateTimeOffset.UnixEpoch, []).Waiting.Single().Discussed, Is.True);
        Assert.That(await LiveContext.Confirm(agenda, sources, id, ZipCode.Ref ?? throw new AssertionException("no ref"), CancellationToken.None), Is.False, "once");
    }

    private static BriefItem Item(int number, string title, string why) =>
        new() { Source = "github", SourceName = "GitHub", Kind = BriefKinds.Order[0], Ref = new ContextRef("acme", "Widgets", number), Title = title, Why = why };

    private sealed class CountingSource(Action looked) : IContextSource
    {
        public string Key => "github";

        public string Name => "GitHub";

        public bool Configured => true;

        public Task<ContextSourceState> State(CancellationToken ct) => Task.FromResult(new ContextSourceState { Key = Key, Name = Name, Configured = true });

        public Task<IReadOnlyList<KnownRepository>> Repositories(CancellationToken ct) => Task.FromResult<IReadOnlyList<KnownRepository>>([]);

        public Task<ContextFacet> Look(ContextRef target, CancellationToken ct)
        {
            looked();
            return Task.FromResult(new ContextFacet { Source = Key, SourceName = Name, Kind = "pullRequest", Title = "Fix the zip code lookup on checkout", State = "OPEN" });
        }
    }
}
