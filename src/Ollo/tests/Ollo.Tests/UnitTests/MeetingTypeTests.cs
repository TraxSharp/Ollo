using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using Ollo.Catalog;
using Ollo.Machines;
using Ollo.Obsidian;
using Ollo.Summaries;
using Ollo.Trains.Transcribe;

namespace Ollo.Tests.UnitTests;

/// <summary>
/// Meeting types: what the model is asked for, how loosely its sections are read, and the sections' round trip through
/// an Obsidian note, notes written before types included.
/// </summary>
[TestFixture]
public class MeetingTypeTests
{
    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web) { RespectNullableAnnotations = false, RespectRequiredConstructorParameters = false };

    private static MeetingType Standup => MeetingTypes.Find("standup", []) ?? throw new InvalidOperationException("No Standup.");

    [Test]
    public void General_IsAskedExactlyWhatItWasBefore()
    {
        Assert.That(NotesPrompt.SystemFor(MeetingTypes.General), Is.SameAs(NotesPrompt.System));
        Assert.That(NotesPrompt.SchemaFor(MeetingTypes.General), Is.SameAs(NotesPrompt.Schema));
    }

    [Test]
    public void AType_AddsItsSections_ToThePromptAndTheSchema()
    {
        var system = NotesPrompt.SystemFor(Standup);
        var schema = NotesPrompt.SchemaFor(Standup);

        Assert.That(system, Does.StartWith(NotesPrompt.System + "\nMeeting type: Standup."));
        Assert.That(system, Does.Contain("- Blockers: per person"));
        Assert.That(schema["required"]?.AsArray().Select(r => r?.GetValue<string>()), Does.Contain("sections"));
        Assert.That(schema["properties"]?["sections"]?["required"]?.AsArray().Select(r => r?.GetValue<string>()), Is.EqualTo(new[] { "Yesterday", "Today", "Blockers" }));
        Assert.That(NotesPrompt.Schema["properties"]?["sections"], Is.Null, "the shared schema is left as it was");
    }

    [Test]
    public void Sections_AreReadLoosely_InTheTypesOrder()
    {
        var notes = Model("""{ "gist": "g", "sections": { "blockers": ["- Dana: waiting on keys"], "Yesterday": "Sam: shipped the form\nDana: reviewed it", "Other": ["x"] } }""");

        var kept = notes.ToNotes([], Standup);

        Assert.That(kept.Type, Is.EqualTo("standup"));
        Assert.That(kept.TypeName, Is.EqualTo("Standup"));
        Assert.That(kept.Sections?.Select(s => s.Name), Is.EqualTo(new[] { "Yesterday", "Blockers" }), "an empty or missing section is dropped, an unknown one ignored");
        Assert.That(kept.Sections?[0].Items, Is.EqualTo(new[] { "Sam: shipped the form", "Dana: reviewed it" }));
        Assert.That(kept.Sections?[1].Items, Is.EqualTo(new[] { "Dana: waiting on keys" }));
    }

    [Test]
    public void Sections_AsAListOfNamedLists_AreReadToo()
    {
        var notes = Model("""{ "gist": "g", "sections": [{ "name": "Today", "items": [{ "text": "Sam: tests" }, 3] }] }""");

        Assert.That(notes.ToNotes([], Standup).Sections?.Single().Items, Is.EqualTo(new[] { "Sam: tests" }));
    }

    [Test]
    public void AModelThatLeavesSectionsOut_StillGivesNotes()
    {
        var notes = Model("""{ "gist": "g", "summary": "s" }""");

        Assert.That(notes.ToNotes([], Standup).Sections, Is.Empty);
        Assert.That(notes.ToNotes([], MeetingTypes.General).Sections, Is.Null, "General has none");
        Assert.That(notes.ToNotes([], MeetingTypes.General).Type, Is.Null);
    }

    [Test]
    public void TheMergePrompt_ForGeneral_HasNoSections()
    {
        var merge = NotesPrompt.ForMerge("about", [Model("""{ "gist": "g" }""")]);

        Assert.That(merge, Does.Not.Contain("sections"));
    }

    [Test]
    public void Corrections_ApplyToSections()
    {
        var summary = new MeetingSummary
        {
            Notes = new MeetingNotes { Sections = [new NoteSection { Name = "Today", Items = ["deploy k 8 s"] }] },
            Model = "m",
            Parts = 1,
            MadeAt = DateTimeOffset.UnixEpoch,
        };

        var fixed_ = new Corrector([new CorrectionRule { From = "K 8 S", To = "Kubernetes" }]).Fix(summary);

        Assert.That(fixed_?.Notes.Sections?[0].Items[0], Is.EqualTo("deploy Kubernetes"));
    }

    [Test]
    public void ANotesSections_RoundTrip_ThroughObsidian()
    {
        var notes = Notes() with
        {
            Type = "standup",
            TypeName = "Standup",
            Sections = [new NoteSection { Name = "Yesterday", Items = ["Sam: shipped the form"] }, new NoteSection { Name = "Blockers", Items = ["Dana: keys", "Sam: none"] }],
        };
        var text = NoteWriter.Render(Source(notes), TimeZoneInfo.Utc);

        Assert.That(text, Does.Contain("project: \"[[Client X]]\"\ntype: \"Standup\"\n"));
        Assert.That(text, Does.Contain("## Summary\nWe talked.\n\n## Standup\n### Yesterday\n- Sam: shipped the form\n\n### Blockers\n- Dana: keys\n- Sam: none\n\n## Decisions\n"));

        var back = NoteImport.Parse(text, TimeZoneInfo.Utc)?.Notes;

        Assert.That(back?.Summary, Is.EqualTo("We talked."));
        Assert.That(back?.Type, Is.EqualTo("standup"));
        Assert.That(back?.TypeName, Is.EqualTo("Standup"));
        Assert.That(back?.Sections?.Select(s => (s.Name, string.Join('|', s.Items))), Is.EqualTo(new[] { ("Yesterday", "Sam: shipped the form"), ("Blockers", "Dana: keys|Sam: none") }));
        Assert.That(back?.Decisions, Is.EqualTo(new[] { "Ship Friday" }));
        Assert.That(NoteWriter.Render(Source(back ?? notes), TimeZoneInfo.Utc), Is.EqualTo(text), "written again, the note is the same");
    }

    [Test]
    public void ANoteOfATypeThisCopyDoesntKnow_KeepsItsSections_WithoutAKey()
    {
        var notes = Notes() with { Type = "my-board", TypeName = "Board review", Sections = [new NoteSection { Name = "Votes", Items = ["3 for"] }] };
        var text = NoteWriter.Render(Source(notes), TimeZoneInfo.Utc);

        var unknown = NoteImport.Parse(text, TimeZoneInfo.Utc)?.Notes;
        var known = NoteImport.Parse(text, TimeZoneInfo.Utc, [new MeetingType { Key = "my-board-2", Name = "board review" }])?.Notes;

        Assert.That(unknown?.Type, Is.Null);
        Assert.That(unknown?.Sections?.Single().Items, Is.EqualTo(new[] { "3 for" }));
        Assert.That(unknown?.Summary, Is.EqualTo("We talked."));
        Assert.That(known?.Type, Is.EqualTo("my-board-2"), "known by its name, whatever its key elsewhere");
    }

    [Test]
    public void ANoteWrittenBeforeTypes_IsReadAsBefore_AndWrittenTheSame()
    {
        var text = NoteWriter.Render(Source(Notes()), TimeZoneInfo.Utc);

        Assert.That(text, Does.Not.Contain("type:"));
        var back = NoteImport.Parse(text, TimeZoneInfo.Utc)?.Notes;
        Assert.That(back?.Sections, Is.Null);
        Assert.That(back?.TypeName, Is.Null);
        Assert.That(back?.Summary, Is.EqualTo("We talked."));
    }

    [Test]
    public void ASummaryWithItsOwnHeadings_StaysTheSummary()
    {
        // The summary is free Markdown: a heading of its own that isn't the type's stays in it.
        var notes = Notes() with
        {
            Summary = "We talked.\n\n## Blockers\nNone.",
            Type = "standup",
            TypeName = "Standup",
            Sections = [new NoteSection { Name = "Today", Items = ["Sam: tests"] }],
        };

        var back = NoteImport.Parse(NoteWriter.Render(Source(notes), TimeZoneInfo.Utc), TimeZoneInfo.Utc)?.Notes;

        Assert.That(back?.Summary, Is.EqualTo("We talked.\n\n## Blockers\nNone."));
        Assert.That(back?.Sections?.Single().Name, Is.EqualTo("Today"));
    }

    [Test]
    public void EditingTheNote_StillReadsTicksAndMyNotes_PastTheSections()
    {
        var notes = Notes() with { Type = "standup", TypeName = "Standup", Sections = [new NoteSection { Name = "Today", Items = ["Sam: tests"] }] };
        var edited = NoteWriter.Render(Source(notes), TimeZoneInfo.Utc)
            .Replace("- [ ] **You**: Send the notes", "- [x] **You**: Send the notes", StringComparison.Ordinal)
            .Replace(NoteWriter.MyNotesHint + "\n", NoteWriter.MyNotesHint + "\nMine.\n", StringComparison.Ordinal);

        var edit = NoteReader.Read(edited, TimeZoneInfo.Utc);

        Assert.That(edit.Done, Is.EqualTo(new[] { "Send the notes" }));
        Assert.That(edit.MyNotes, Is.EqualTo("Mine."));
    }

    [Test]
    public void ATypeIsTheMeetings_ElseItsProjects_ElseGeneral()
    {
        IReadOnlyList<MeetingType> custom = [new MeetingType { Key = "my-board", Name = "Board" }];

        Assert.That(MeetingTypes.Of(meeting: "interview", project: "standup", custom).Key, Is.EqualTo("interview"));
        Assert.That(MeetingTypes.Of(meeting: null, project: "my-board", custom).Key, Is.EqualTo("my-board"));
        Assert.That(MeetingTypes.Of(meeting: "deleted", project: null, custom), Is.SameAs(MeetingTypes.General), "a type you deleted is General");
        Assert.That(MeetingTypes.BuiltIn.Select(t => t.Name).Where(MeetingTypes.Reserved.Contains), Is.Empty);
    }

    private static ModelNotes Model(string json) => JsonSerializer.Deserialize<ModelNotes>(json, Web) ?? throw new InvalidOperationException("No notes.");

    private static MeetingNotes Notes() =>
        new()
        {
            Gist = "We agreed the plan.",
            Summary = "We talked.",
            Decisions = ["Ship Friday"],
            ActionItems = [new ActionItem { Owner = "You", Task = "Send the notes" }],
            Questions = ["When?"],
            Tags = ["design"],
        };

    private static NoteSource Source(MeetingNotes notes) =>
        new(
            new TimelineMeeting
            {
                Sha256 = new string('b', 64),
                FileName = "standup.m4a",
                State = "Summarized",
                AudioSeconds = 600,
                AnnouncedAt = DateTimeOffset.Parse("2026-11-29T09:00:00Z", CultureInfo.InvariantCulture),
                UpdatedAt = DateTimeOffset.Parse("2026-11-29T09:00:00Z", CultureInfo.InvariantCulture),
                Title = "Standup",
                Tags = ["design"],
                Archived = false,
            },
            "Client X",
            new MeetingSummary { Notes = notes, Model = "m", Parts = 1, MadeAt = DateTimeOffset.UnixEpoch },
            [new TranscriptLine(0, 4, "You", "Hello."), new TranscriptLine(4.5, 9, "Speaker 1", "Hi there.")]
        );
}
