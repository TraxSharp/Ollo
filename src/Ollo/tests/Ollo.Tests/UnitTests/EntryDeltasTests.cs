using System.Text.Json;
using System.Text.Json.Nodes;
using Ollo.Machines;

namespace Ollo.Tests.UnitTests;

/// <summary>
/// The entry's list changes apply to the context as stored when each lands: two made from the same earlier read both
/// stick, whichever lands first.
/// </summary>
[TestFixture]
public class EntryDeltasTests
{
    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web)
    {
        RespectNullableAnnotations = false,
        RespectRequiredConstructorParameters = false,
    };

    private static JsonObject Entry() => EntryMachine.ContextFor(new string('a', 64), recordedAt: null);

    private static JsonNode? Input<T>(T input) => JsonSerializer.SerializeToNode(input, Web);

    private static EntryContext Read(JsonObject context) => context.Deserialize<EntryContext>(Web) ?? throw new AssertionException("no context");

    [Test]
    public void TwoTicks_BothStick()
    {
        var first = EntryDeltas.TickDone(Entry(), Input(new TickDoneInput { Task = "Send the notes", Done = true }));
        var both = EntryDeltas.TickDone(first, Input(new TickDoneInput { Task = "Book the room", Done = true }));

        Assert.That(Read(both).Done, Is.EquivalentTo(new[] { "Send the notes", "Book the room" }));
        var untick = EntryDeltas.TickDone(both, Input(new TickDoneInput { Task = "SEND THE NOTES", Done = false }));
        Assert.That(Read(untick).Done, Is.EqualTo(new[] { "Book the room" }), "the same text in any case is one item");
    }

    [Test]
    public void TwoReviews_BothStick_AndALaterChoiceReplacesTheEarlier()
    {
        var first = EntryDeltas.Review(Entry(), Input(new SetReviewedInput { Kind = "decision", Text = "Ship it", Keep = true }));
        var both = EntryDeltas.Review(first, Input(new SetReviewedInput { Kind = "action", Text = "Send the notes", Keep = false }));
        Assert.That(Read(both).Reviewed, Has.Length.EqualTo(2));

        var changed = EntryDeltas.Review(both, Input(new SetReviewedInput { Kind = "decision", Text = " ship it ", Keep = false }));
        Assert.That((Read(changed).Reviewed ?? []).Single(r => string.Equals(r.Kind, "decision", StringComparison.Ordinal)).Keep, Is.False);
        var forgotten = EntryDeltas.Review(changed, Input(new SetReviewedInput { Kind = "decision", Text = "Ship it" }));
        Assert.That((Read(forgotten).Reviewed ?? []).Select(r => r.Kind), Is.EqualTo(new[] { "action" }));
    }

    [Test]
    public void WhatWasFiled_IsKeptPerSource_AndFilingAgainThereReplacesIt()
    {
        static FiledItem Filed(string source, string url) =>
            new() { Kind = "action", Text = "Send the notes", Source = source, How = "issue", Target = "acme/web", Url = url, Title = "Send the notes", At = "2026-12-03T15:00:00Z" };
        var first = EntryDeltas.RecordFiled(Entry(), Input(new RecordFiledInput { Filed = Filed("github", "u1") }));
        var both = EntryDeltas.RecordFiled(first, Input(new RecordFiledInput { Filed = Filed("server:tracker.example.org", "u2") }));
        var again = EntryDeltas.RecordFiled(both, Input(new RecordFiledInput { Filed = Filed("github", "u3") with { Text = " send the notes " } }));

        Assert.That((Read(again).Filed ?? []).Select(f => (f.Source, f.Url)), Is.EquivalentTo(new[] { ("server:tracker.example.org", "u2"), ("github", "u3") }));
        Assert.That(Read(EntryDeltas.Forget(again, input: null)).Filed, Is.Null, "a discarded meeting forgets what was filed");
    }

    [Test]
    public void NotesAdded_AreMergedInTimeOrder_WithoutDuplicates()
    {
        var first = EntryDeltas.AddMarks(Entry(), Input(new AddMarksInput { Marks = [new Mark { At = 5, Text = "later" }] }));
        var both = EntryDeltas.AddMarks(first, Input(new AddMarksInput { Marks = [new Mark { At = 1, Text = "sooner" }, new Mark { At = 5, Text = "later" }] }));

        Assert.That((Read(both).Marks ?? []).Select(m => m.Text), Is.EqualTo(new[] { "sooner", "later" }));
    }

    [Test]
    public void AutoTags_KeepATagYouAddedMeanwhile_AndNeverComeBackOnceRemoved()
    {
        var entry = Entry();
        entry["tags"] = new JsonArray("mine");

        var tagged = EntryDeltas.AutoTag(entry, Input(new AutoTagInput { Suggested = ["budget", "Mine"] }));
        Assert.That(Read(tagged).Tags, Is.EqualTo(new[] { "mine", "budget" }));
        Assert.That(Read(tagged).AutoTagged, Is.EqualTo(new[] { "budget", "Mine" }));

        tagged["tags"] = new JsonArray("mine");
        var again = EntryDeltas.AutoTag(tagged, Input(new AutoTagInput { Suggested = ["budget", "roadmap"] }));
        Assert.That(Read(again).Tags, Is.EqualTo(new[] { "mine", "roadmap" }), "budget was removed, so it is not added again");
    }
}
