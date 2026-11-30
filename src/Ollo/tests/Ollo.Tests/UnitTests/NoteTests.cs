using Ollo.Catalog;
using Ollo.Obsidian;
using Ollo.Summaries;
using Ollo.Trains.Transcribe;

namespace Ollo.Tests.UnitTests;

[TestFixture]
public class NoteTests
{
    private static readonly TimeZoneInfo Denver = TimeZoneInfo.FindSystemTimeZoneById("America/Denver");

    private static NoteSource Source(string? notes = null, string[]? done = null) =>
        new(
            new TimelineMeeting
            {
                Sha256 = new string('a', 64),
                FileName = "Recording 2026-11-29 10.24.ogg",
                State = "Summarized",
                AudioSeconds = 2340,
                AnnouncedAt = DateTimeOffset.Parse("2026-11-29T17:30:00Z", System.Globalization.CultureInfo.InvariantCulture),
                UpdatedAt = DateTimeOffset.Parse("2026-11-29T17:30:00Z", System.Globalization.CultureInfo.InvariantCulture),
                RecordedAt = DateTimeOffset.Parse("2026-11-29T17:24:00Z", System.Globalization.CultureInfo.InvariantCulture),
                Title = "Kickoff: \"Client X\"",
                Tags = ["design"],
                Notes = notes,
                Done = done ?? [],
                Archived = false,
            },
            "Client X",
            new MeetingSummary
            {
                Notes = new MeetingNotes
                {
                    Gist = "We agreed the plan.",
                    Summary = "- One\n- Two",
                    Decisions = ["Ship Friday"],
                    ActionItems = [new ActionItem { Owner = "You", Task = "Send the notes" }, new ActionItem { Owner = "Speaker 1", Task = "Book the room" }],
                    Questions = [],
                },
                Model = "m",
                Parts = 1,
                MadeAt = DateTimeOffset.UnixEpoch,
            },
            [new TranscriptLine(0, 4, "You", "Hello."), new TranscriptLine(4.5, 9, "Speaker 1", "Hi there.")]
        );

    [Test]
    public void ANote_HasItsPropertiesInLocalTime_AndLinksTheProject()
    {
        var text = NoteWriter.Render(Source(), Denver);

        Assert.That(text, Does.StartWith("---\nmeeting: \"" + new string('a', 64) + "\"\ntitle: \"Kickoff: \\\"Client X\\\"\"\ndate: 2026-11-29T10:24\nminutes: 39\nproject: \"[[Client X]]\"\ntags:\n  - \"meeting\"\n  - \"design\"\n"));
        Assert.That(text, Does.Contain("> We agreed the plan."));
        Assert.That(text, Does.Contain("- [ ] **You**: Send the notes"));
        Assert.That(text, Does.Contain("**Speaker 1** [0:04] Hi there."));
        Assert.That(NoteWriter.FileName(Source().Meeting, Denver), Is.EqualTo("2026-11-29 10.24 Kickoff Client X.md"));
    }

    [Test]
    public void WhatObsidianWritesBack_IsReadAsTheEdit()
    {
        // Obsidian rewrites properties its own way: plain strings, block lists; and you tick a box and add notes.
        var edited = NoteWriter.Render(Source(), Denver)
            .Replace("title: \"Kickoff: \\\"Client X\\\"\"", "title: Kickoff, renamed", StringComparison.Ordinal)
            .Replace("date: 2026-11-29T10:24", "date: 2026-11-28T09:00", StringComparison.Ordinal)
            .Replace("project: \"[[Client X]]\"", "project: \"[[Client Y]]\"", StringComparison.Ordinal)
            .Replace("  - \"design\"\n", "  - design\n  - \"#followup\"\n", StringComparison.Ordinal)
            .Replace("- [ ] **Speaker 1**: Book the room", "- [x] **Speaker 1**: Book the room", StringComparison.Ordinal)
            .Replace(NoteWriter.MyNotesHint + "\n", NoteWriter.MyNotesHint + "\nBring the budget.\n%% private %%\nAnd the deck.\n", StringComparison.Ordinal);

        var edit = NoteReader.Read(edited, Denver);

        Assert.That(edit.Title, Is.EqualTo("Kickoff, renamed"));
        Assert.That(edit.RecordedAt, Is.EqualTo(DateTimeOffset.Parse("2026-11-28T16:00:00Z", System.Globalization.CultureInfo.InvariantCulture)));
        Assert.That(edit.ProjectName, Is.EqualTo("Client Y"));
        Assert.That(edit.Tags, Is.EqualTo(new[] { "design", "followup" }));
        Assert.That(edit.Done, Is.EqualTo(new[] { "Book the room" }));
        Assert.That(edit.MyNotes, Is.EqualTo("Bring the budget.\n\nAnd the deck."));
    }

    [Test]
    public void ATickedItem_StaysTicked_WhenTheNoteIsWrittenAgain()
    {
        var text = NoteWriter.Render(Source(notes: "Mine.", done: ["book the room"]), Denver);

        Assert.That(text, Does.Contain("- [x] **Speaker 1**: Book the room"));
        Assert.That(NoteReader.Read(text, Denver).MyNotes, Is.EqualTo("Mine."));
        Assert.That(NoteWriter.Render(Source(notes: "Mine.", done: ["book the room"]), Denver), Is.EqualTo(text), "the same meeting gives the same note");
    }

    [Test]
    public void InlineListsAndQuotedTitles_AreRead()
    {
        var edit = NoteReader.Read("---\ntitle: 'It''s here'\ntags: [meeting, a, \"b c\"]\nproject:\n---\nbody", Denver);

        Assert.That(edit.Title, Is.EqualTo("It's here"));
        Assert.That(edit.Tags, Is.EqualTo(new[] { "a", "b c" }));
        Assert.That(edit.ProjectName, Is.Null);
        Assert.That(edit.MyNotes, Is.Null);
    }
}
