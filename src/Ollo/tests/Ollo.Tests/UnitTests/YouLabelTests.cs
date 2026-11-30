using Ollo.Tests.Fakes;
using Ollo.Trains.Transcribe;

namespace Ollo.Tests.UnitTests;

[TestFixture]
public class YouLabelTests
{
    private string _dir = "";

    [SetUp]
    public void Start() => _dir = Directory.CreateTempSubdirectory("you-label-").FullName;

    [TearDown]
    public void Stop() => Directory.Delete(_dir, recursive: true);

    [Test]
    public async Task TurnsLoudOnTheLeft_AreYou_AndTheRestKeepTheirSpeaker()
    {
        // You for 0–10 s, the call for 10–30 s, both at once for 30–40 s.
        var channels = await Write(Tone(40, loudUntil: 10, loudAfter: 30), Tone(40, loudUntil: 0, loudAfter: 10)).ConfigureAwait(false);
        SpeakerTurn[] turns =
        [
            new(0.5, 9.5, "speaker_00"),
            new(10.5, 29.5, "speaker_01"),
            new(30.5, 39.5, "speaker_01"),
        ];

        var labelled = await YouLabel.Apply(turns, channels, CancellationToken.None).ConfigureAwait(false);

        Assert.That(labelled.Select(t => t.Speaker), Is.EqualTo(new[] { "You", "speaker_01", "speaker_01" }));
    }

    [Test]
    public async Task SilenceOnBoth_IsNotYou()
    {
        var channels = await Write(new byte[16000 * 2 * 4], new byte[16000 * 2 * 4]).ConfigureAwait(false);

        var labelled = await YouLabel.Apply([new SpeakerTurn(0, 4, "speaker_00")], channels, CancellationToken.None).ConfigureAwait(false);

        Assert.That(labelled[0].Speaker, Is.EqualTo("speaker_00"));
    }

    [Test]
    public async Task ATurnPastTheEndOfTheAudio_IsReadAsFarAsItGoes()
    {
        var channels = await Write(Tone(5, loudUntil: 5, loudAfter: double.MaxValue), Tone(5, loudUntil: 0, loudAfter: double.MaxValue)).ConfigureAwait(false);

        var labelled = await YouLabel.Apply([new SpeakerTurn(3, 9, "speaker_00"), new SpeakerTurn(7, 9, "speaker_01")], channels, CancellationToken.None).ConfigureAwait(false);

        Assert.That(labelled.Select(t => t.Speaker), Is.EqualTo(new[] { "You", "speaker_01" }));
    }

    private static byte[] Tone(double seconds, double loudUntil, double loudAfter) =>
        FakeTools.Tone(seconds, loudUntil, loudAfter);

    private async Task<ChannelPcm> Write(byte[] left, byte[] right)
    {
        var channels = new ChannelPcm(Path.Combine(_dir, "left.pcm"), Path.Combine(_dir, "right.pcm"));
        await File.WriteAllBytesAsync(channels.Left, left).ConfigureAwait(false);
        await File.WriteAllBytesAsync(channels.Right, right).ConfigureAwait(false);
        return channels;
    }
}
