using Microsoft.Extensions.Options;

namespace Ollo.Audio;

/// <summary>
/// Every file a meeting has is named by its SHA-256. The app reads only the intake file a meeting in
/// <c>Announced</c> expects; it never scans a folder.
/// </summary>
public sealed class MeetingPaths(IOptions<OlloOptions> options)
{
    private readonly OlloOptions _options = options.Value;

    public string Intake(string sha256) => Path.Combine(_options.DataRoot, "intake", Checked(sha256));

    public string WorkDir(string sha256) => Path.Combine(_options.DataRoot, "work", Checked(sha256));

    public string Transcript(string sha256) =>
        Path.Combine(_options.DataRoot, "transcripts", Checked(sha256) + ".md");

    public string TranscriptJson(string sha256) =>
        Path.Combine(_options.DataRoot, "transcripts", Checked(sha256) + ".json");

    public string Summary(string sha256) =>
        Path.Combine(_options.DataRoot, "summaries", Checked(sha256) + ".json");

    public string SummaryMarkdown(string sha256) =>
        Path.Combine(_options.DataRoot, "summaries", Checked(sha256) + ".md");

    /// <summary>The meeting's search index: its transcript, decisions and action items as embedding vectors.</summary>
    public string Index(string sha256) => Path.Combine(_options.DataRoot, "index", Checked(sha256) + ".json");

    /// <summary>The Obsidian note the app offers the Mac, named by the hash (the Mac names it by date and title).</summary>
    public string Note(string sha256) => Path.Combine(_options.DataRoot, "notes", Checked(sha256) + ".md");

    /// <summary>Bumped whenever a note is offered, so the Mac's sync job can tell without its key that there is work.</summary>
    public string NotesOutbox => Path.Combine(_options.DataRoot, "notes", "outbox.version");

    /// <summary>The page's last Sync now request (its id), read by the Mac's sync job without its key.</summary>
    public string SyncRequest => Path.Combine(_options.DataRoot, "notes", "sync.request");

    /// <summary>"on" or "off": whether the Mac's sync job syncs on its own (read without its key, like the outbox).</summary>
    public string AutoSyncSetting => Path.Combine(_options.DataRoot, "notes", "autosync");

    /// <summary>A note the Mac's sync job copied in after you edited it in Obsidian.</summary>
    public string NoteEdit(string sha256) => Path.Combine(_options.DataRoot, "notes-in", Checked(sha256));

    public string Stt(params string[] parts) => Path.Combine([_options.SttRoot, .. parts]);

    public string Sherpa(params string[] parts) =>
        Path.Combine([_options.SttRoot, _options.SherpaDir, .. parts]);

    /// <summary>A hash is the only thing that becomes a file name, so it is held to 64 lowercase hex digits.</summary>
    public static bool IsSha256(string value) =>
        value.Length == 64 && value.All(c => char.IsAsciiDigit(c) || c is >= 'a' and <= 'f');

    private static string Checked(string sha256) =>
        IsSha256(sha256)
            ? sha256
            : throw new ArgumentException("Not a lowercase hex SHA-256.", nameof(sha256));
}
