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
        ["Cloud:Provider"] = "Off by default. anthropic, openai or custom: a cloud model for meetings outside Keep-local projects. Speech recognition stays on this computer.",
        ["Cloud:Url"] = "With custom: the API's https:// address. Ollo reaches that one host, and no other on the internet.",
        ["Cloud:Model"] = "The cloud model for summaries, Ask and the live \"so far\"; empty: the provider's default.",
        ["Cloud:DecisionModel"] = "The cloud model for the checks and the live agenda (asked every 20 s while recording); empty: the provider's smaller default.",
        ["Cloud:EmbeddingModel"] = "The cloud embedding model, used only without a local EmbeddingModel; empty: the provider's default (Anthropic has none: search by words).",
        ["Cloud:ApiKey"] = "The cloud provider's API key: a secret, never shown or logged.",
        ["Cloud:Consent"] = "When you agreed to what the cloud model is sent. Without it the cloud model stays off.",
        ["Cloud:MaxConcurrent"] = "Requests in flight to the cloud provider at once.",
        ["Cloud:TimeoutMinutes"] = "How long one cloud request may take before it is given up.",
        ["KeysDir"] = "A folder holding the keys, one file each (Docker's ollo_keys volume).",
        ["Keys:User"] = "The key this page signs in with.",
        ["Keys:Sync"] = "The key the sync job uses to deliver recordings and move notes.",
    };
}
