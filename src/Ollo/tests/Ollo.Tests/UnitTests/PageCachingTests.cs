using Microsoft.AspNetCore.Http;
using Ollo.Intake;

namespace Ollo.Tests.UnitTests;

/// <summary>The page is checked again on each load, so an update replaces a cached old page; hashed assets are kept.</summary>
[TestFixture]
public class PageCachingTests
{
    [TestCase("/")]
    [TestCase("/index.html")]
    [TestCase("/meetings/7")]
    [TestCase("/assetsx/a.js")]
    public void The_page_is_checked_again_each_time(string path) =>
        Assert.That(PageCaching.For(new PathString(path)), Is.EqualTo("no-cache"));

    [TestCase("/assets/index-BmXw5fQv.js")]
    [TestCase("/assets/index-C1a2.css")]
    public void Hashed_assets_are_kept(string path) =>
        Assert.That(PageCaching.For(new PathString(path)), Is.EqualTo("public, max-age=31536000, immutable"));
}
