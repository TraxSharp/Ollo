// ---------------------------------------------------------------------------
// Ollo: recordings in, speaker-labelled transcripts out, on the CPU.
//
// Every conversation with the outside is a move on a state machine (README, decision 9). The Mac's sync job
// and the user call role-gated mutations under `dispatch`; each fires one trigger on a Meeting, which the
// machine checks against its stored state and either applies or refuses with a typed reason. The Meeting's
// Transcribing state invokes the Transcribe train, and the scheduler runs it.
//
// Configuration (appsettings.json, or OLLO__... in the environment):
//   Ollo:DataRoot           intake/, work/, transcripts/ and meetings.db live here
//   Ollo:Keys:Sync          the Mac sync job's API key (role Sync)
//   Ollo:Keys:User          the user's API key (roles User and Operator)
//   Ollo:KeysDir            optional: a folder with one file per key (Docker's ollo_keys volume)
//   Ollo:ModelUrl, :Model   the model server for summaries (default http://localhost:1234/v1, qwen3.6-35b-a3b)
//   Ollo:DecisionModel      optional: a decision model on that server (/systemone), such as nimble-9b-v3
//   Ollo:DecisionChatModel  optional, without one: a small chat model there for the decisions, such as qwen/qwen3.5-4b
//   Ollo:EmbeddingModel     optional: an embedding model on that server (/embeddings), such as qwen3-embedding-0.6b
//   Ollo:Cloud:*            optional, off by default: a cloud model (anthropic, openai or custom) for meetings outside
//                           Keep-local projects; needs :Consent and the secret :ApiKey (Cloud/CloudOptions.cs)
//   Ollo:Context:*          optional, off by default: context sources a live meeting looks issues and pull requests up
//                           in (GitHub with the secret :GitHub:Token, context servers at :Servers:N:Url) (Context/)
//   Ollo:TimeZone          the time zone for the Obsidian notes' dates and file names
//   Ollo:AllowedHosts       the Host names it answers to, ;-separated (default localhost;127.0.0.1;[::1]; * for any)
//   ConnectionStrings:Trax      optional; defaults to SQLite at <DataRoot>/meetings.db
//
//   http://127.0.0.1:5400/trax/graphql     send X-Api-Key with every operation
//   http://127.0.0.1:5400/trax/dashboard   the operations console (paste the user key)
//   http://127.0.0.1:5400/mcp              your meetings for AI apps (MCP, read-only); send X-Api-Key
//   http://127.0.0.1:5400/                  the Ollo page; its recorder uploads to PUT /recordings/<sha256>,
//                                           and plays kept audio from GET /recordings/<sha256>/audio
// ---------------------------------------------------------------------------

using System.Security.Cryptography;
using Ollo.Audio;
using Ollo.Auth;
using Ollo.Catalog;
using Ollo.Cloud;
using Ollo.Decisions;
using Ollo.History;
using Ollo.Intake;
using Ollo.Live;
using Ollo.Machines;
using Ollo.Mcp;
using Ollo.Summaries;
using Ollo.Trains.Health;
using Ollo.Trains.Notes;
using Trax.Api.Auth.ApiKey;
using Trax.Api.Dashboard.Extensions;
using Trax.Api.Extensions;
using Trax.Api.GraphQL.Extensions;
using Trax.Api.GraphQL.PersistedOperations.Extensions;
using Trax.Effect.Data.Extensions;
using Trax.Effect.Data.Sqlite.Extensions;
using Trax.Effect.Extensions;
using Trax.Effect.JunctionProvider.Progress.Extensions;
using Trax.Effect.Provider.Parameter.Extensions;
using Trax.Mediator.Extensions;
using Trax.Scheduler.Extensions;
using Trax.Scheduler.Services.Scheduling;
using Trax.StateMachine.Persistence;

var builder = WebApplication.CreateBuilder(args);

builder.Services.Configure<OlloOptions>(builder.Configuration.GetSection(OlloOptions.Section));
var options =
    builder.Configuration.GetSection(OlloOptions.Section).Get<OlloOptions>()
    ?? new OlloOptions();
Directory.CreateDirectory(Path.Combine(options.DataRoot, "intake"));

// The model server reads every transcript: Ollo uses one on this Mac or your own network only, and says so at once
// rather than at the first summary (Summaries/PrivateNetwork.cs). Every connection is checked again as it is made.
if (string.IsNullOrEmpty(options.ModelSocket)
    && await PrivateNetwork.Refusal(options.ModelUrl, System.Net.Dns.GetHostAddressesAsync, CancellationToken.None).ConfigureAwait(false) is { } refusal)
    throw new InvalidOperationException(refusal);

// -- Who may call --------------------------------------------------------------
// Two keys, two roles. No key in configuration means nobody can call: the host still starts (the tests start
// it that way), and every operation is refused.
// In a container the keys are files in their own volume or secret (one per key, named like Ollo__Keys__Sync),
// mounted read-only at Ollo:KeysDir: ops/docker/local.sh makes them, ops/server/keys.sh sends them from where you keep them.
var keysDir = builder.Configuration["Ollo:KeysDir"];
if (!string.IsNullOrEmpty(keysDir))
    builder.Configuration.AddKeyPerFile(keysDir, optional: true, reloadOnChange: false);
// In the Mac app (mac/), the app starts this host as its child and writes the keys it has (from the Keychain or
// a command, or made fresh) to its stdin, one "Sync=<key>" or "User=<key>" per line, then a blank line: never on the
// command line, in the environment or in a file, where another process could read them.
if (builder.Configuration.GetValue<bool>("Ollo:KeysFromStdin"))
    builder.Configuration.AddInMemoryCollection(KeysFromStdin.ReadStdin());
var syncKey = builder.Configuration["Ollo:Keys:Sync"];
var userKey = builder.Configuration["Ollo:Keys:User"];
if (!string.IsNullOrEmpty(syncKey) || !string.IsNullOrEmpty(userKey))
    builder.Services.AddTraxApiKeyAuth(keys =>
    {
        if (!string.IsNullOrEmpty(syncKey))
            keys.Add(syncKey, id: "mac-sync", OlloRoles.Sync);
        if (!string.IsNullOrEmpty(userKey))
            keys.Add(userKey, id: "user", OlloRoles.User, OlloRoles.Operator);
    });

// -- The opt-in cloud model (Cloud/) -------------------------------------------------
// Off unless a provider is set, agreed to (Ollo:Cloud:Consent) and has a key (read above, with the other keys). Then
// Ollo may reach exactly that provider's HTTPS host as well; every other public address stays refused.
var cloud = CloudSetup.From(builder.Configuration.GetSection(OlloOptions.Section).Get<OlloOptions>() ?? new OlloOptions());
if (cloud.Problem is { } cloudProblem)
    throw new InvalidOperationException(cloudProblem);
if (cloud.On && !string.IsNullOrEmpty(options.ModelSocket))
    throw new InvalidOperationException(
        "The server deployment doesn't support a cloud model yet: its app has no network but the model server's socket (docs/server.md). Unset Ollo:Cloud:Provider."
    );
builder.Services.AddSingleton(cloud);
builder.Services.AddSingleton<CloudStatus>();
builder.Services.AddScoped<ModelPlace>();
builder.Services
    .AddHttpClient<CloudModel>(http => http.Timeout = Timeout.InfiniteTimeSpan)
    .ConfigurePrimaryHttpMessageHandler(() => CloudConnections.Handler(CloudConnections.For(cloud)));

builder.Services.AddAuthentication();
builder.Services.AddAuthorization();
builder.Services.AddHostAndFraming(options.AllowedHosts);
builder.Services.AddIdentityProof();
// Your meetings for AI apps, read-only, over the Model Context Protocol at /mcp (Mcp/).
builder.Services.AddMcp();

// -- Trax ------------------------------------------------------------------------
// SQLite: one host, one file. It holds the runs, the work queue and every Meeting's snapshot.
//   AddStateMachines comes after AddEffects and before AddMediator.
//   MaxActiveJobs(1): one Transcribe at a time; it uses all 6 CPUs.
var database =
    builder.Configuration.GetConnectionString("Trax")
    ?? $"Data Source={Path.Combine(options.DataRoot, "meetings.db")}";
builder.Services.AddTrax(trax =>
    trax.AddEffects(effects =>
            // Every decision a train asks (Decisions/) is recorded against its run, in trax.decision: what a retry
            // replays. Its state (the lines a question is about) is recorded only as a hash keyed for this run of the
            // app, so nothing outside it can tell what it was about; a retry after a restart asks again.
            // A run's input and output are kept only for trains that carry none of a meeting's words (History/).
            effects
                .UseSqlite(database)
                .AddDecisionRecording(decisions => decisions.HashStatesWith(RandomNumberGenerator.GetBytes(32)))
                .SaveTrainParameters(configure: RunHistory.Configure)
                .AddJunctionProgress()
        )
        .AddStateMachines(typeof(MeetingMachine).Assembly)
        .AddMediator(typeof(MeetingMachine).Assembly)
        .AddScheduler(scheduler =>
            scheduler
                .MaxActiveJobs(1)
                // ModelLink and summaries (Trains/Health). Each run leaves a metadata row; an hour of them is kept.
                .Schedule<IHealthTrain>("health", new HealthInput(), Every.Seconds(30))
                // Obsidian notes (Trains/Notes): written and offered when a meeting changes.
                .Schedule<IExportNotesTrain>("export-notes", new ExportNotesInput(), Every.Seconds(20))
                .AddMetadataCleanup(cleanup =>
                {
                    cleanup.AddTrainType<IHealthTrain>(TimeSpan.FromHours(1));
                    cleanup.AddTrainType<IExportNotesTrain>(TimeSpan.FromHours(1));
                })
        )
);

builder.Services.AddScoped<ISnapshotPrincipal, TraxCallerSnapshotPrincipal>();
builder.Services.AddScoped<RunContent>();
builder.Services.AddHostedService<ForgetOnStart>();
builder.Services.AddSingleton<MeetingPaths>();
builder.Services.AddSingleton<AudioHasher>();
builder.Services.AddSingleton<SpeechTools>();
builder.Services.AddSingleton<IToolRunner, ProcessToolRunner>();

builder.Services.AddScoped<MeetingCatalog>();
builder.Services.AddSingleton<ModelStatus>();
builder.Services.AddSingleton<ModelLoading>();
builder.Services.AddSingleton<KeyHandoffs>();
builder.Services.AddScoped<Ollo.Index.MeetingIndexer>();
builder.Services.AddScoped<Ollo.Trains.Summarize.EarlierMeetings>();

// The model server (Summaries/). A long meeting's summary can take minutes.
builder.Services
    .AddHttpClient<ModelClient>(http => http.Timeout = TimeSpan.FromMinutes(30))
    .ConfigurePrimaryHttpMessageHandler(services =>
        ModelClient.Handler(services.GetRequiredService<Microsoft.Extensions.Options.IOptions<OlloOptions>>().Value)
    );

// The decider the trains' Decide, Gate and Switch steps ask: Nimble on the model server, or the chat model (Decisions/).
builder.Services.AddOlloDeciders();

// Live transcription while the page records: sessions in memory, one decoding worker (Live/).
builder.Services.AddSingleton<LiveSessions>();
builder.Services.AddSingleton<LiveEngine>();
builder.Services.AddHostedService(services => services.GetRequiredService<LiveEngine>());
// Flags moments and keeps a "so far" while the page records (Live/LiveTagger.cs, Trains/Live/Tag and Gist).
// The live agenda's checks run in the same ticks (Live/Agenda).
builder.Services.AddSingleton<Ollo.Live.Agenda.LiveChecks>();
builder.Services.AddScoped<Ollo.Live.Agenda.ProjectMemories>();
builder.Services.AddScoped<Ollo.Live.LivePast>();
builder.Services.AddSingleton<LiveTagger>();
// Context sources (Context/): GitHub and context servers; each off until set up. Only references go out, never the transcript.
Ollo.Context.ContextSetup.AddContextSources(builder.Services);
builder.Services.AddHostedService(services => services.GetRequiredService<LiveTagger>());

// The page's documents (web/src/graphql, registered from the client.documents.json trax client writes) run by id.
// Inline documents still run, logged (shadow mode): the Mac's sync job and the ops scripts send them.
builder.Services.AddTraxGraphQL(graphql =>
    graphql
        .ExposeOperationQueries()
        .ExposeOperationMutations()
        .GateOperations(roles: OlloRoles.Operator)
        .UsePersistedOperations(persisted =>
        {
            persisted
                .SingleNode()
                .RequirePersisted(require: false)
                .LogNonPersistedRequests(log: true)
                .GateManagement(roles: OlloRoles.Operator);
            var documents = Path.Combine(AppContext.BaseDirectory, "client.documents.json");
            if (File.Exists(documents))
                persisted.ClientDocuments(documents);
        })
);
builder.Services.AddHealthChecks().AddTraxHealthCheck();

var app = builder.Build();

// Only the names in Ollo:AllowedHosts, and no page of the app in a frame (Auth/HostAndFraming.cs).
app.UseHostAndFraming();
app.UseAuthentication();
app.UseAuthorization();
app.UseRateLimiter();
app.UseTraxGraphQL();
app.MapHealthChecks("/trax/health");

// The console's page itself carries no data; everything it shows comes through the operations namespace,
// which needs the Operator role. Nothing reaches the host but through the ingress (127.0.0.1:5400 on the Mac) or a
// server's Tailscale sidecar.
app.UseTraxApiDashboard(dashboard => dashboard.AllowAnonymousShell());

// The page's recorder uploads here, with the user key, after startRecording (Intake/RecordingUpload.cs).
app.MapRecordingUpload();
app.MapRecordingAudio();
app.MapLiveAudio();
Ollo.Live.Agenda.LiveAgendaRoutes.MapLiveAgenda(app);
Ollo.Context.ContextRoutes.MapContext(app);
Ollo.Context.FilingRoutes.MapFiling(app);
app.MapNoteFiles();
// "Open in Browser" from the Mac app hands the page the user key through a one-time code (Intake/KeyHandoff.cs).
app.MapKeyHandoff();
// Before sending a key, the Mac app, the page and the sync job check it is this server that answers (Intake/Identity.cs).
app.MapIdentity();
// AI apps (Claude Code, Claude Desktop, Cursor…) read your meetings here, with the user key, and change nothing (Mcp/McpEndpoint.cs).
app.MapMcp();

// The Ollo page (web/, built into wwwroot). Like the console's shell it carries no data; it asks for the user
// key and reads everything through GraphQL. index.html is checked again on every load and the hashed assets kept
// for good, so an update's page replaces the old one in the Mac app's web view (Intake/PageCaching.cs).
app.UseDefaultFiles();
app.UseStaticFiles(new StaticFileOptions { OnPrepareResponse = PageCaching.Apply });
app.MapFallbackToFile("index.html", new StaticFileOptions { OnPrepareResponse = PageCaching.Apply });

await app.RunTraxAsync(args).ConfigureAwait(false);

