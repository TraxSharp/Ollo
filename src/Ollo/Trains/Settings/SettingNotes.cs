namespace Ollo.Trains.Settings;

/// <summary>What each setting does, in a line, for the Settings view.</summary>
internal static class SettingNotes
{
    public static readonly IReadOnlyDictionary<string, string> About = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["DataRoot"] = "Where the app keeps recordings in progress, transcripts, summaries, notes and its database.",
        ["KeepAudio"] = "Keep each recording after its transcript is written. Off: the audio is deleted as soon as the transcript exists.",
        ["SttRoot"] = "Where the speech models and sherpa-onnx are installed in the image.",
        ["SherpaDir"] = "The sherpa-onnx folder inside SttRoot.",
        ["ClusterThreshold"] = "How readily voices are told apart: higher finds fewer speakers.",
        ["Threads"] = "CPU threads for transcribing a finished recording.",
        ["MaxChunkSeconds"] = "The longest piece of one speaker's turn decoded at once.",
        ["ChunksPerBatch"] = "Pieces decoded together; more is faster but uses more memory.",
        ["TimeZone"] = "Your time zone, for the times in notes and their file names.",
        ["ModelUrl"] = "The model server's OpenAI-compatible address, for summaries and questions.",
        ["Model"] = "The model the server lists, used for summaries and questions.",
        ["ModelSocket"] = "A Unix socket to reach the model server through, instead of TCP.",
        ["ModelApiKey"] = "The model server's API key, sent as a bearer token.",
        ["ModelOnDemand"] = "Load the model (LM Studio) only while summarizing, and unload it after ModelIdleMinutes; frees its memory between meetings.",
        ["ModelIdleMinutes"] = "With ModelOnDemand: minutes without a call before the model is unloaded.",
        ["ModelContext"] = "With ModelOnDemand: the room, in tokens, the model is loaded with.",
        ["SummaryPartChars"] = "How much transcript goes to the model in one call; longer meetings are summarized in parts.",
        ["LiveThreads"] = "CPU threads for the live transcript while recording.",
        ["LiveMaxSpeechSeconds"] = "The longest stretch of one person talking before the live transcript shows it.",
        ["KeysDir"] = "A folder holding the keys, one file each (Docker's ollo_keys volume).",
        ["Keys:User"] = "The key this page signs in with.",
        ["Keys:Sync"] = "The key the sync job uses to deliver recordings and move notes.",
    };
}
