using Ollo.Context;
using Ollo.Mcp;
using Ollo.Summaries;

namespace Ollo.Tests.UnitTests;

/// <summary>
/// The issues and pull requests a summarized meeting named, kept with the turns that named them: spoken ones by the
/// repositories the sources know, and ones written in full even with no source set up. And what <c>meetings_about</c>
/// takes as a reference.
/// </summary>
[TestFixture]
public class MeetingReferencesTests
{
    private static readonly RepositoryNames Names = new([new KnownRepository("acme", "WidgetShop"), new KnownRepository("TraxSharp", "Ollo")], "");

    private static readonly Turn[] Meeting =
    [
        new(1, 0, "Dana", "Morning. Let's start with WidgetShop."),
        new(2, 12, "Sam", "PR two thirty eight is still red, the geocoder test fails."),
        new(3, 40, "Dana", "Then we hold the release until it's green."),
        new(4, 75, "Sam", "Also issue 12 on the Ollo repo, and WidgetShop #238 again."),
    ];

    [Test]
    public void SpokenReferences_AreKept_WithTheTurnsThatNamedThem()
    {
        var found = MeetingReferences.Find(Meeting, Names);

        Assert.That(found.Select(r => r.Ref), Is.EqualTo(new[] { "acme/WidgetShop#238", "TraxSharp/Ollo#12" }));
        var pr = found[0];
        Assert.That(pr.Mentions.Select(m => m.Turn), Is.EqualTo(new[] { 2, 4 }), "the repository named in turn 1 carries to turn 2");
        Assert.That(pr.Mentions[0].At, Is.EqualTo(12));
        Assert.That(pr.Mentions[0].Lines, Is.EqualTo(new[]
        {
            "#1 [0:00] Dana: Morning. Let's start with WidgetShop.",
            "#2 [0:12] Sam: PR two thirty eight is still red, the geocoder test fails.",
            "#3 [0:40] Dana: Then we hold the release until it's green.",
        }), "the turn before and after, with who said them and when");
        Assert.That(pr.Mentions[1].Lines, Has.Count.EqualTo(2), "the last turn has none after it");
    }

    [Test]
    public void WithNoSource_OnlyReferencesWrittenInFull_Count()
    {
        Turn[] turns =
        [
            new(1, 0, "Dana", "PR 238 in WidgetShop is red."),
            new(2, 5, "Sam", "I filed acme/WidgetShop#240 and https://github.com/TraxSharp/Ollo/pull/7 for it."),
            new(3, 9, "Dana", "And #241?"),
        ];

        var found = MeetingReferences.Find(turns, RepositoryNames.None);

        Assert.That(found.Select(r => r.Ref), Is.EqualTo(new[] { "acme/WidgetShop#240", "TraxSharp/Ollo#7" }));
    }

    [Test]
    public void ALongTurn_IsCut_AroundTheMention()
    {
        var talk = string.Concat(Enumerable.Repeat("and then some more talk ", 60));
        Turn[] turns = [new(1, 0, "Dana", talk + "about TraxSharp/Ollo#5 here. " + talk)];

        var line = MeetingReferences.Find(turns, RepositoryNames.None)[0].Mentions[0].Lines[0];

        Assert.That(line, Does.Contain("TraxSharp/Ollo#5").And.StartWith("#1 [0:00] Dana: …").And.EndWith("…"));
        Assert.That(line.Length, Is.LessThan(MeetingReferences.LineChars + 40));
    }

    [Test]
    public void AReferenceNamedOften_KeepsItsFirstMentions()
    {
        var turns = Enumerable.Range(1, 20).Select(i => new Turn(i, i, "Dana", "TraxSharp/Ollo#5 again")).ToList();

        Assert.That(MeetingReferences.Find(turns, RepositoryNames.None)[0].Mentions, Has.Count.EqualTo(MeetingReferences.MostMentions));
    }

    [TestCase("TraxSharp/Ollo#12", "traxsharp/ollo#12", true)]
    [TestCase("ollo#12", "TraxSharp/Ollo#12", true)]
    [TestCase("TraxSharp/Ollo", "TraxSharp/Ollo#99", true)]
    [TestCase("https://github.com/TraxSharp/Ollo/issues/12", "TraxSharp/Ollo#12", true)]
    [TestCase("https://github.com/TraxSharp/Ollo/pull/12/", "TraxSharp/Ollo#12", true)]
    [TestCase("TraxSharp/Ollo#12", "TraxSharp/Ollo#120", false)]
    [TestCase("Other/Ollo#12", "TraxSharp/Ollo#12", false)]
    public void AQuery_MatchesTheReferences_ItNames(string query, string reference, bool matches) =>
        Assert.That(McpRefQuery.Parse(query).Matches(reference), Is.EqualTo(matches));

    [TestCase("#12")]
    [TestCase("what about PR 12")]
    [TestCase("TraxSharp/Ollo#0")]
    public void ANonReference_IsAnArgumentError(string query) =>
        Assert.Throws<McpArgumentException>(() => McpRefQuery.Parse(query));

    [Test]
    public void APlainWord_IsNoReferenceToSearchFor()
    {
        Assert.That(McpRefQuery.Named("pricing"), Is.Null);
        Assert.That(McpRefQuery.Named("ollo#12")?.ToString(), Is.EqualTo("ollo#12"));
        Assert.That(McpRefQuery.Named("what did we decide"), Is.Null);
    }
}
