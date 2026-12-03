namespace Ollo.Audio;

/// <summary>Where the app keeps its files and finds the speech tools. Bound from the <c>Ollo</c> section.</summary>
public sealed class OlloOptions
{
    public const string Section = "Ollo";

    /// <summary>
    /// The names the app answers to (the Host header), separated by <c>;</c>: on a Mac, the loopback names. A server or
    /// a proxy that reaches it by another name adds that name. <c>*</c> answers to any.
    /// </summary>
    public string AllowedHosts { get; set; } = "localhost;127.0.0.1;[::1]";

    /// <summary>Holds <c>intake/</c>, <c>work/</c>, <c>transcripts/</c> and the SQLite database.</summary>
    public string DataRoot { get; set; } = "data";

    /// <summary>
    /// Keep a meeting's audio after its transcript is written. Off by default: the recording is deleted as soon as the
    /// transcript exists (the summary and the note need only the transcript), and when a meeting is discarded.
    /// </summary>
    public bool KeepAudio { get; set; }

    /// <summary>The models and the prebuilt sherpa-onnx, baked into the image.</summary>
    public string SttRoot { get; set; } = "/opt/stt";

    public string SherpaDir { get; set; } = "sherpa";

    /// <summary>
    /// Speaker clustering threshold; higher finds fewer speakers. 1.0 from the 2026-11-28 sweep over three AMI
    /// meetings: right or one extra at 1.0, right at 1.1, collapsed to 1 or 2 speakers at 1.2. The lower side of
    /// the cliff, since an extra speaker can be merged and two people folded into one cannot be split.
    /// </summary>
    public double ClusterThreshold { get; set; } = 1.0;

    public int Threads { get; set; } = 6;

    /// <summary>Longest piece of one speaker's turn decoded at once. Longer turns are split.</summary>
    public double MaxChunkSeconds { get; set; } = 30;

    /// <summary>Chunks per sherpa-onnx call. Every chunk in one call is padded to the longest; 4 fits in 6 GB.</summary>
    public int ChunksPerBatch { get; set; } = 4;

    /// <summary>Your time zone (IANA), for the times in notes and their file names.</summary>
    public string TimeZone { get; set; } = "UTC";

    /// <summary>The model server's OpenAI-compatible API (LM Studio, Ollama, llama-server), for summaries.</summary>
    public string ModelUrl { get; set; } = "http://localhost:1234/v1";

    /// <summary>The model identifier the server lists (LM Studio's alias, or llama-server's repo name).</summary>
    public string Model { get; set; } = "qwen3.6-35b-a3b";

    /// <summary>
    /// Optional: a Unix socket to reach the model server through instead of TCP (on a server, a systemd socket that
    /// forwards to the model server on the host's loopback, which the pod cannot reach). <see cref="ModelUrl"/> still gives
    /// the path, e.g. <c>http://llm/v1</c>.
    /// </summary>
    public string? ModelSocket { get; set; }

    /// <summary>Optional: the model server's API key (llama-server's --api-key-file), sent as a bearer token.</summary>
    public string? ModelApiKey { get; set; }

    /// <summary>
    /// How much transcript goes to the model in one call, in characters (about four to a token). The model has 64K
    /// tokens; this leaves room for the instructions and the answer. A longer meeting is summarized in parts, then merged.
    /// </summary>
    public int SummaryPartChars { get; set; } = 140_000;

    /// <summary>
    /// Load the summary model only while it's needed (LM Studio): before a summary, the app loads it with
    /// <see cref="ModelContext"/> tokens of room; once nothing has used it for <see cref="ModelIdleMinutes"/>, the app
    /// unloads it, freeing its memory between meetings. Only a model the app loaded itself is unloaded. Off: the model
    /// stays as you loaded it.
    /// </summary>
    public bool ModelOnDemand { get; set; }

    /// <summary>With <see cref="ModelOnDemand"/>: minutes without a call before the app unloads the model.</summary>
    public int ModelIdleMinutes { get; set; } = 10;

    /// <summary>With <see cref="ModelOnDemand"/>: the room, in tokens, the model is loaded with.</summary>
    public int ModelContext { get; set; } = 32_768;

    /// <summary>Threads for live transcription while recording. The rest stay free for the browser's uploads and the app.</summary>
    public int LiveThreads { get; set; } = 4;

    /// <summary>The longest stretch of one person talking that live transcription waits for before showing it.</summary>
    public float LiveMaxSpeechSeconds { get; set; } = 6;

    /// <summary>
    /// Optional: a typed decision model on the same model server, answering <c>POST {ModelUrl}/systemone</c> (Nimble in
    /// llama-server's router, named as its preset is, such as <c>nimble-9b-v3</c>). It checks the notes against the
    /// transcript, follows up earlier action items, spots reversed decisions and flags moments live. Without one, the
    /// chat model answers the same questions, more slowly and less calibrated.
    /// </summary>
    public string? DecisionModel { get; set; }

    /// <summary>
    /// Optional, without <see cref="DecisionModel"/>: a small chat model on the same model server that answers the
    /// decision questions instead of the chat model, through the same chat API, such as <c>qwen/qwen3.5-4b</c>. Load it
    /// beside the chat model and keep it loaded: Ollo never loads or unloads it, even with <see cref="ModelOnDemand"/>.
    /// Since it doesn't take the chat model's place, live checks go on while a summary holds the chat model.
    /// </summary>
    public string? DecisionChatModel { get; set; }

    /// <summary>
    /// Optional: an embedding model on the same model server (<c>POST {ModelUrl}/embeddings</c>), such as
    /// <c>qwen3-embedding-0.6b</c>. Without one, questions find meetings by their words only, and earlier action items
    /// and decisions are matched to a meeting by words too.
    /// </summary>
    public string? EmbeddingModel { get; set; }

    /// <summary>How often live transcription asks the decision model about the last few lines.</summary>
    public TimeSpan LiveTagEvery { get; set; } = TimeSpan.FromSeconds(20);

    /// <summary>How often live transcription asks the chat model for a short "so far". Zero turns it off.</summary>
    public TimeSpan LiveGistEvery { get; set; } = TimeSpan.FromMinutes(5);

    /// <summary>The opt-in cloud model (<c>Ollo:Cloud:*</c>, Cloud/CloudOptions.cs): off unless set and agreed to.</summary>
    public Cloud.CloudOptions Cloud { get; set; } = new();

    /// <summary>Context sources (<c>Ollo:Context:*</c>, Context/ContextOptions.cs): GitHub and context servers; each off until set up.</summary>
    public Context.ContextOptions Context { get; set; } = new();

    /// <summary>How often a live meeting's newest lines are read for issues and pull requests (no model: as soon as they're heard).</summary>
    public TimeSpan LiveContextEvery { get; set; } = TimeSpan.FromSeconds(3);
}
