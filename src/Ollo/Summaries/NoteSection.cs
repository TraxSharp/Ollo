namespace Ollo.Summaries;

/// <summary>
/// One of the extra sections a meeting type adds to the summary (Standup's Blockers, say): short points the model
/// wrote. They are the model's summary, like the summary's text: not checked against the transcript.
/// </summary>
public sealed record NoteSection
{
    public string Name { get; init; } = "";

    public IReadOnlyList<string> Items { get; init; } = [];
}
