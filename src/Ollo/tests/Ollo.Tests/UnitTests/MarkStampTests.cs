using Ollo.Machines;

namespace Ollo.Tests.UnitTests;

/// <summary>A note's moment reads as minutes:seconds, and a time no recording has reads as the nearest sane one.</summary>
[TestFixture]
public class MarkStampTests
{
    [TestCase(0, "0:00")]
    [TestCase(5.9, "0:05")]
    [TestCase(754, "12:34")]
    [TestCase(3 * 3600 + 61, "181:01")]
    public void AMoment_ReadsAsMinutesAndSeconds(double at, string expected) =>
        Assert.That(new Mark { At = at }.Stamp(), Is.EqualTo(expected));

    [TestCase(1e15)]
    [TestCase(double.MaxValue)]
    [TestCase(double.PositiveInfinity)]
    [TestCase(double.NaN)]
    [TestCase(-5)]
    public void ATimeNoRecordingHas_StillReads(double at) =>
        Assert.That(() => new Mark { At = at }.Stamp(), Throws.Nothing);
}
