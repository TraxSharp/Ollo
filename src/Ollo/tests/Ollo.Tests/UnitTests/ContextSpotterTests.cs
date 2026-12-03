using Ollo.Context;

namespace Ollo.Tests.UnitTests;

/// <summary>
/// The issues and pull requests a meeting names, found without a model, as speech recognition writes them: numbers in
/// digits or words, repositories by how their names sound, and the repository last named when none is said.
/// </summary>
[TestFixture]
public class ContextSpotterTests
{
    private static readonly KnownRepository Widget = new("acme", "WidgetShop");
    private static readonly KnownRepository Ollo = new("TraxSharp", "Ollo");
    private static readonly KnownRepository Web = new("acme", "web");

    private static readonly RepositoryNames Names = new([Widget, Ollo, Web], "shopfront=acme/WidgetShop");

    private static IReadOnlyList<string> Spot(string text, KnownRepository? focus = null) =>
        ContextSpotter.Spot(text, Names, focus).Found.Select(f => f.Ref.ToString()).ToList();

    [TestCase("Can you pull up PR 238 in WidgetShop?", TestName = "PR, number, in the repository")]
    [TestCase("so widget shop pull request two thirty eight is the one", TestName = "Spoken repository, pull request, number in words")]
    [TestCase("The WidgetShop repo's PR number 238 still fails.", TestName = "The repository's PR number")]
    [TestCase("look at widget-shop #238", TestName = "A hash after the repository")]
    [TestCase("P.R. 238 over in widget shop", TestName = "P.R. spelled out, over in")]
    [TestCase("shopfront PR238", TestName = "An alias, and PR238 as one word")]
    [TestCase("PR two hundred and thirty eight in WidgetShop", TestName = "Two hundred and thirty eight")]
    public void AReference_IsFound(string said) => Assert.That(Spot(said), Is.EqualTo(new[] { "acme/WidgetShop#238" }));

    [Test]
    public void TheRepositoryLastNamed_IsUsed_WhenNoneIsSaid()
    {
        Assert.That(Spot("Let's go through WidgetShop. Issue 7 is blocked by #9, and PR 12 fixes it."),
            Is.EqualTo(new[] { "acme/WidgetShop#7", "acme/WidgetShop#9", "acme/WidgetShop#12" }));
        Assert.That(Spot("and issue 4 too", focus: Ollo), Is.EqualTo(new[] { "TraxSharp/Ollo#4" }));
    }

    [Test]
    public void TheFocus_CarriesOver_ToTheNextLines()
    {
        var (_, focus) = ContextSpotter.Spot("We're in the Ollo repo now.", Names, focus: null);

        Assert.That(focus, Is.EqualTo(Ollo));
        Assert.That(ContextSpotter.Spot("PR 5 is merged", Names, focus).Found.Select(f => f.Ref.ToString()), Is.EqualTo(new[] { "TraxSharp/Ollo#5" }));
    }

    [TestCase("We had 238 people at widget shop.", TestName = "A number that isn't a reference")]
    [TestCase("PR 238 looks good", TestName = "No repository said and none before")]
    [TestCase("the issue is that we had 3 of them", TestName = "Issue as a plain word, a number later")]
    [TestCase("the web PR 12", TestName = "A name too common to stand for a repository alone")]
    public void NothingIsFound(string said) => Assert.That(Spot(said), Is.Empty);

    [Test]
    public void ACommonName_CountsWithItsOwner() =>
        Assert.That(Spot("acme web PR 12"), Is.EqualTo(new[] { "acme/web#12" }));

    [Test]
    public void AReferenceSaidTwice_IsFoundOnce() =>
        Assert.That(Spot("PR 238 in WidgetShop, yes, WidgetShop PR 238"), Is.EqualTo(new[] { "acme/WidgetShop#238" }));

    [TestCase("twenty three", 23)]
    [TestCase("two thirty eight", 238)]
    [TestCase("two hundred and four", 204)]
    [TestCase("twelve oh one", 1201)]
    [TestCase("nineteen", 19)]
    public void SpokenNumbers_AreRead(string said, int value) =>
        Assert.That(SpokenNumbers.Read(said.Split(' '), 0)?.Value, Is.EqualTo(value));

    [Test]
    public void ATypedReference_IsParsed()
    {
        Assert.That(ContextRoutes.Parse("acme/WidgetShop#238", Names, focus: null, out _)?.ToString(), Is.EqualTo("acme/WidgetShop#238"));
        Assert.That(ContextRoutes.Parse("widget shop PR 238", Names, focus: null, out _)?.ToString(), Is.EqualTo("acme/WidgetShop#238"));
        Assert.That(ContextRoutes.Parse("#4", Names, focus: Ollo, out _)?.ToString(), Is.EqualTo("TraxSharp/Ollo#4"));
        Assert.That(ContextRoutes.Parse("nowhere#4", Names, focus: null, out var problem), Is.Null);
        Assert.That(problem, Is.EqualTo("UNKNOWN_REPO"));
        Assert.That(ContextRoutes.Parse("WidgetShop", Names, focus: null, out problem), Is.Null);
        Assert.That(problem, Is.EqualTo("BAD_REF"));
    }
}
