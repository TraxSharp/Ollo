using Ollo.Trains.Transcribe;
using Ollo.Trains.Transcribe.Junctions;

namespace Ollo.Tests.UnitTests;

[TestFixture]
public class ParsingTests
{
    [Test]
    public void FindSpeakers_Parse_ReadsTurnsInOrder()
    {
        var turns = FindSpeakers.Parse("noise\n12.5 -- 17.25 speaker_02\n0.000 -- 3.100 speaker_00\n");

        Assert.That(
            turns,
            Is.EqualTo(new[] { new SpeakerTurn(0, 3.1, "speaker_00"), new SpeakerTurn(12.5, 17.25, "speaker_02") })
        );
    }

    [Test]
    public void DecodeWords_Chunk_SplitsLongTurnsAndDropsSlivers()
    {
        var chunks = DecodeWords.Chunk([new SpeakerTurn(0, 65, "a"), new SpeakerTurn(70, 70.03, "b")], 30);

        Assert.That(chunks.Select(c => (c.Start, c.End)), Is.EqualTo(new[] { (0d, 30d), (30d, 60d), (60d, 65d) }));
    }

    [Test]
    public void DecodeWords_Texts_ReadsOnlyResultLines()
    {
        var texts = DecodeWords.Texts("a.wav\n{\"lang\": \"\", \"text\": \" hi\"}\nlog line\n{\"lang\": \"en\", \"text\": \"there\"}");

        Assert.That(texts, Is.EqualTo(new[] { " hi", "there" }));
    }

    [Test]
    public void WriteTranscript_Markdown_JoinsOneSpeakersChunksAndSkipsSilence()
    {
        var md = WriteTranscript.Markdown(
            [
                new TranscriptLine(0, 30, "Speaker 1", "one"),
                new TranscriptLine(30, 40, "Speaker 1", "two"),
                new TranscriptLine(40, 41, "Speaker 2", ""),
                new TranscriptLine(3725, 3730, "Speaker 2", "three"),
            ]
        );

        Assert.That(md, Is.EqualTo("**Speaker 1** [0:00:00] one two\n\n**Speaker 2** [1:02:05] three\n"));
    }
}
