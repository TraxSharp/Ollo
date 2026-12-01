using Ollo.Catalog;
using Ollo.Obsidian;
using Ollo.Summaries;
using Ollo.Trains.Transcribe;

namespace Ollo.Tests.UnitTests;

[TestFixture]
public class NoteTests
{
    // Far from UTC, and a day ahead of it here: a note shows local times, and its date and file name are the local day.
    private static readonly TimeZoneInfo Local = TimeZoneInfo.FindSystemTimeZoneById("Pacific/Auckland");

    private static NoteSource Source(string? notes = null, string[]? done = null) =>
        new(
            new TimelineMeeting
            {
                Sha256 = new string('a', 64),
                FileName = "Recording 2026-11-30 06.24.ogg",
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
        var text = NoteWriter.Render(Source(), Local);

        Assert.That(text, Does.StartWith("---\nmeeting: \"" + new string('a', 64) + "\"\ntitle: \"Kickoff: \\\"Client X\\\"\"\ndate: 2026-11-30T06:24\nminutes: 39\nproject: \"[[Client X]]\"\ntags:\n  - \"meeting\"\n  - \"design\"\n"));
        Assert.That(text, Does.Contain("> We agreed the plan."));
        Assert.That(text, Does.Contain("- [ ] **You**: Send the notes"));
        Assert.That(text, Does.Contain("**Speaker 1** [0:04] Hi there."));
        Assert.That(NoteWriter.FileName(Source().Meeting, Local), Is.EqualTo("2026-11-30 06.24 Kickoff Client X.md"));
    }

    [Test]
    public void WhatObsidianWritesBack_IsReadAsTheEdit()
    {
        // Obsidian rewrites properties its own way: plain strings, block lists; and you tick a box and add notes.
        var edited = NoteWriter.Render(Source(), Local)
            .Replace("title: \"Kickoff: \\\"Client X\\\"\"", "title: Kickoff, renamed", StringComparison.Ordinal)
            .Replace("date: 2026-11-30T06:24", "date: 2026-11-28T09:00", StringComparison.Ordinal)
            .Replace("project: \"[[Client X]]\"", "project: \"[[Client Y]]\"", StringComparison.Ordinal)
            .Replace("  - \"design\"\n", "  - design\n  - \"#followup\"\n", StringComparison.Ordinal)
            .Replace("- [ ] **Speaker 1**: Book the room", "- [x] **Speaker 1**: Book the room", StringComparison.Ordinal)
            .Replace(NoteWriter.MyNotesHint + "\n", NoteWriter.MyNotesHint + "\nBring the budget.\n%% private %%\nAnd the deck.\n", StringComparison.Ordinal);

        var edit = NoteReader.Read(edited, Local);

        Assert.That(edit.Title, Is.EqualTo("Kickoff, renamed"));
        Assert.That(edit.RecordedAt, Is.EqualTo(DateTimeOffset.Parse("2026-11-27T20:00:00Z", System.Globalization.CultureInfo.InvariantCulture)));
        Assert.That(edit.ProjectName, Is.EqualTo("Client Y"));
        Assert.That(edit.Tags, Is.EqualTo(new[] { "design", "followup" }));
        Assert.That(edit.Done, Is.EqualTo(new[] { "Book the room" }));
        Assert.That(edit.MyNotes, Is.EqualTo("Bring the budget.\n\nAnd the deck."));
    }

    [Test]
    public void ATickedItem_StaysTicked_WhenTheNoteIsWrittenAgain()
    {
        var text = NoteWriter.Render(Source(notes: "Mine.", done: ["book the room"]), Local);

        Assert.That(text, Does.Contain("- [x] **Speaker 1**: Book the room"));
        Assert.That(NoteReader.Read(text, Local).MyNotes, Is.EqualTo("Mine."));
        Assert.That(NoteWriter.Render(Source(notes: "Mine.", done: ["book the room"]), Local), Is.EqualTo(text), "the same meeting gives the same note");
    }

    [Test]
    public void InlineListsAndQuotedTitles_AreRead()
    {
        var edit = NoteReader.Read("---\ntitle: 'It''s here'\ntags: [meeting, a, \"b c\"]\nproject:\n---\nbody", Local);

        Assert.That(edit.Title, Is.EqualTo("It's here"));
        Assert.That(edit.Tags, Is.EqualTo(new[] { "a", "b c" }));
        Assert.That(edit.ProjectName, Is.Null);
        Assert.That(edit.MyNotes, Is.Null);
    }

    [Test]
    public void AHeadingInYourNotes_KeepsTheRestOfThem()
    {
        var mine = "Thoughts\n## Follow-up\n- call Bob\n\n### Later\nMore.";
        var text = NoteWriter.Render(Source(notes: mine), Local);

        Assert.That(NoteReader.Read(text, Local).MyNotes, Is.EqualTo(mine));
    }

    [Test]
    public void ASummaryWithItsOwnActionItemsHeading_DoesNotHideYourTicks()
    {
        var source = Source();
        var summary = source.Summary is { } given ? given with { Notes = given.Notes with { Summary = "We met.\n\n## Action Items\n- Plan the launch" } } : null;
        var text = NoteWriter.Render(source with { Summary = summary }, Local)
            .Replace("- [ ] **Speaker 1**: Book the room", "- [x] **Speaker 1**: Book the room", StringComparison.Ordinal);

        Assert.That(NoteReader.Read(text, Local).Done, Is.EqualTo(new[] { "Book the room" }));
        var imported = NoteImport.Parse(text, Local);
        Assert.That(imported?.Notes?.Summary, Is.EqualTo("We met.\n\n## Action Items\n- Plan the launch"), "the summary keeps its own heading");
        Assert.That(imported?.Notes?.ActionItems.Select(a => a.Task), Is.EqualTo(new[] { "Send the notes", "Book the room" }));
    }

    [Test]
    public void ANoteWithNoTranscriptHeading_OrNoMeetingHash_IsNotAMeetingNote()
    {
        var text = NoteWriter.Render(Source(), Local);

        Assert.That(NoteImport.Parse(text.Replace("## Transcript\n", "", StringComparison.Ordinal), Local), Is.Null);
        Assert.That(NoteImport.Parse(text.Replace("meeting: \"" + new string('a', 64), "meeting: \"" + new string('A', 64), StringComparison.Ordinal), Local), Is.Null);
        Assert.That(NoteImport.Parse("just some text", Local), Is.Null);
    }

    [Test]
    public void ATranscriptWithNoTurns_IsReadAsEmpty()
    {
        var text = NoteWriter.Render(Source(), Local);
        var cut = text[..(text.IndexOf("## Transcript\n", StringComparison.Ordinal) + "## Transcript\n".Length)];

        var note = NoteImport.Parse(cut, Local);

        Assert.That(note?.Lines, Is.Empty);
        Assert.That(note?.AudioSeconds, Is.EqualTo(39 * 60));
    }

    [Test]
    public void AnAbsurdTimeStamp_IsReadAsText_AndDoesNotThrow()
    {
        var text = NoteWriter.Render(Source(), Local) + "**Speaker 2** [99999999999:00] Too late.\n> [!note] 99999999999:00\n> Nope\n";

        var note = NoteImport.Parse(text, Local);

        Assert.That(note?.Lines.Select(l => l.Speaker), Is.EqualTo(new[] { "You", "Speaker 1" }));
        Assert.That(note?.Lines[^1].Text, Does.Contain("Too late."));
        Assert.That(note?.Marks, Is.Empty);
    }
}
