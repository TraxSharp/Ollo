import Darwin
import Foundation

/// The Ollo server, run by the app as its child in "This Mac" mode: the same host as on a server, listening only on
/// 127.0.0.1. Its two keys come from where Settings keeps them (Keys: made fresh, the Keychain, or a command) and are
/// written to its stdin, never to its command line, its environment or a file. It is restarted if it stops on its own, and stopped when the app quits.
@MainActor
final class LocalServer {
    struct Failure: LocalizedError {
        let message: String
        /// The end of server.log, for the troubleshooting details.
        var log: String = ""
        var errorDescription: String? { message }
    }

    /// How much transcript goes to the model in one call, set from the room the model is loaded with (AIModels).
    var summaryPartChars: Int?

    /// The opt-in cloud model's API key (CloudKey.forServer), handed over on stdin with the others; nil: the server runs
    /// with the AI app on this Mac only, whatever CloudSettings says.
    var cloudKey: String?

    /// The GitHub token for the context sources (GitHubToken.forServer), handed over on stdin with the keys; nil: no
    /// GitHub cards.
    var githubToken: String?

    /// The Jira API token (JiraToken.forServer), handed over on stdin with the keys; nil: no Jira cards.
    var jiraToken: String?

    private var process: Process?
    private var stopping = false
    /// The running server's pid, for stopping one an earlier copy of the app left behind.
    private let pidFile: URL
    /// How long a server is given to finish its work when asked to stop, before it is made to.
    var grace: Duration = .seconds(8)
    private var restarts: [Date] = []
    /// Called when the server stopped on its own and couldn't be brought back.
    var onFailure: ((String, String) -> Void)?
    /// Called as soon as the server stopped on its own, before it is restarted.
    var onStopped: (() -> Void)?
    /// Called when a server that stopped on its own is running again.
    var onRestarted: (() -> Void)?

    var url: URL { Config.localURL }
    var isRunning: Bool { process?.isRunning == true }

    init(pidFile: URL = Paths.serverPid) {
        self.pidFile = pidFile
    }

    /// Starts the server with these keys, waits until it answers its health check, and checks it is ours.
    func start(userKey: String, syncKey: String) async throws {
        stopping = false
        // Just after a restart the old server may still be letting go of the port: give it a few seconds.
        for _ in 0..<25 where !Self.portIsFree(Config.localPort) { try await Task.sleep(for: .milliseconds(400)) }
        // Asked to stop meanwhile (Delete All, Uninstall, another restart): no server is started.
        try Task.checkCancellation()
        try launch(userKey: userKey, syncKey: syncKey)
        try await waitUntilHealthy()
        // Answering the health check proves nothing: anything on the port could. Before the page or the sync job gets
        // a key, the server proves it holds the user key (ServerIdentity). If it can't, nothing is sent, and the
        // server this start launched is stopped.
        do {
            try await ServerIdentity.verify(server: url, key: userKey)
        } catch {
            await stop()
            throw Failure(message: error.localizedDescription, log: Paths.tail("server.log"))
        }
    }

    private func launch(userKey: String, syncKey: String) throws {
        let exe = Paths.server.appendingPathComponent("Ollo")
        guard FileManager.default.isExecutableFile(atPath: exe.path) else {
            throw Failure(message: "This copy of Ollo was built without its server. Build it with mac/build-server.sh, then mac/build.sh.")
        }
        stopLeftover()
        try Paths.prepareData()
        guard Self.portIsFree(Config.localPort) else {
            throw Failure(message: "Another app on this Mac is using the port Ollo needs (\(Config.localPort)). Quit it, or choose another port in Settings → General, then try again.")
        }

        let p = Process()
        p.executableURL = exe
        p.currentDirectoryURL = Paths.server
        var args = [
            "--urls=\(url.absoluteString)",
            "--contentRoot=\(Paths.server.path)",
            "--Ollo:KeysFromStdin=true",
            "--Ollo:DataRoot=\(Paths.data.path)",
            "--Ollo:SttRoot=\(Paths.stt.path)",
            "--Ollo:SherpaDir=sherpa",
            "--Ollo:TimeZone=\(TimeZone.current.identifier)",
            "--Ollo:Threads=\(Self.performanceCores())",
        ]
        if let modelURL = Config.modelURL {
            // Set in Settings, which checks it, or with `defaults write`, which doesn't.
            guard PrivateNetwork.allows(url: modelURL) else {
                throw Failure(message: PrivateNetwork.refusal(modelURL) + " Choose another in Settings → AI Models.")
            }
            args.append("--Ollo:ModelUrl=\(modelURL)")
        }
        if let model = Config.model { args.append("--Ollo:Model=\(model)") }
        if Config.modelOnDemand {
            args.append("--Ollo:ModelOnDemand=true")
            args.append("--Ollo:ModelContext=\(AIModels.neededContext)")
        }
        if let embed = Config.embeddingModel { args.append("--Ollo:EmbeddingModel=\(embed)") }
        if let decide = Config.decisionModel { args.append("--Ollo:DecisionModel=\(decide)") }
        if let chars = summaryPartChars { args.append("--Ollo:SummaryPartChars=\(chars)") }
        if cloudKey != nil { args += CloudSettings.arguments }
        for url in ContextSettings.servers {
            // Set with `defaults write`, which doesn't check it: the server starts without that one.
            if let refusal = ContextSettings.serverRefusal(url) { Paths.note(refusal + " Ollo starts without that context server (Settings → Connections).") }
        }
        args += ContextSettings.arguments
        args += JiraSettings.arguments
        p.arguments = args
        // ffmpeg and ffprobe are found on PATH (ConvertToWav, DecodeWords).
        p.environment = [
            "PATH": "\(Paths.stt.appendingPathComponent("ffmpeg").path):/usr/bin:/bin:/usr/sbin:/sbin",
            "HOME": Flavor.home.path,
            "TMPDIR": FileManager.default.temporaryDirectory.path,
            "ASPNETCORE_ENVIRONMENT": "Production",
            "DOTNET_CLI_TELEMETRY_OPTOUT": "1",
            "DOTNET_NOLOGO": "1",
        ]
        let log = Paths.log("server.log")
        p.standardOutput = log
        p.standardError = log
        try track(p, userKey: userKey, syncKey: syncKey)
    }

    /// Runs `p` as the server: hands it the keys on its stdin, and hears when it ends.
    func track(_ p: Process, userKey: String, syncKey: String) throws {
        let input = Pipe()
        p.standardInput = input
        p.terminationHandler = { [weak self] proc in
            let status = proc.terminationStatus
            Task { @MainActor in self?.ended(proc, status: status, userKey: userKey, syncKey: syncKey) }
        }
        try p.run()
        process = p
        try? "\(p.processIdentifier)".write(to: pidFile, atomically: true, encoding: .utf8)
        let handover = Self.handover(userKey: userKey, syncKey: syncKey, cloudKey: CloudSettings.isOn ? cloudKey : nil,
                                     githubToken: githubToken, jiraToken: jiraToken)
        ChildInput.send(handover, to: input)
    }

    /// What the server reads on its stdin: its keys, one per line, then a blank line (Auth/KeysFromStdin.cs).
    nonisolated static func handover(userKey: String, syncKey: String, cloudKey: String?, githubToken: String? = nil, jiraToken: String? = nil) -> String {
        "Sync=\(syncKey)\nUser=\(userKey)\n" + (cloudKey.map { "Cloud=\($0)\n" } ?? "")
            + (githubToken.map { "GitHub=\($0)\n" } ?? "") + (jiraToken.map { "Jira=\($0)\n" } ?? "") + "\n"
    }

    private func waitUntilHealthy() async throws {
        let health = url.appendingPathComponent("trax/health")
        let deadline = Date().addingTimeInterval(120) // the first start creates the database
        while Date() < deadline {
            guard isRunning else {
                throw Failure(message: "Ollo's server stopped while starting. Try again; if it keeps happening, the details below say why.", log: Paths.tail("server.log"))
            }
            var request = URLRequest(url: health)
            request.timeoutInterval = 2
            if let (_, response) = try? await URLSession.shared.data(for: request),
               (response as? HTTPURLResponse)?.statusCode == 200 { return }
            try await Task.sleep(for: .milliseconds(400))
        }
        throw Failure(message: "Ollo's server didn't answer within two minutes. Try again; if it keeps happening, the details below say why.", log: Paths.tail("server.log"))
    }

    /// A server ended. Only the current one counts: one stopped earlier may end after its successor has started,
    /// and is neither a crash nor a reason to touch the new one.
    func ended(_ proc: Process, status: Int32, userKey: String, syncKey: String) {
        guard proc === process else { return }
        process = nil
        try? FileManager.default.removeItem(at: pidFile)
        guard !stopping else { return }
        onStopped?()
        restarts = restarts.filter { $0.timeIntervalSinceNow > -300 } + [Date()]
        guard restarts.count <= 3 else {
            onFailure?("Ollo's server stopped (exit \(status)) and kept stopping, so it wasn't restarted again.", Paths.tail("server.log"))
            return
        }
        Task {
            try? await Task.sleep(for: .seconds(2))
            guard !stopping else { return }
            do {
                try await start(userKey: userKey, syncKey: syncKey)
                onRestarted?()
            } catch {
                onFailure?(error.localizedDescription, (error as? Failure)?.log ?? "")
            }
        }
    }

    /// Stops the server: asks it to (SIGTERM, which lets the host finish its work), insists after the grace period,
    /// and returns once it has ended. Cancelling the task that asked doesn't cut the grace period short.
    func stop() async {
        stopping = true
        guard let p = process else { return }
        if p.isRunning {
            p.terminate()
            await Self.waitForExit(p, upTo: grace)
            if p.isRunning {
                kill(p.processIdentifier, SIGKILL)
                await Self.waitForExit(p, upTo: .seconds(5))
            }
        }
        if process === p { process = nil }
        try? FileManager.default.removeItem(at: pidFile)
    }

    /// Waits until `p` has ended, or `limit` has passed, whether or not the calling task is cancelled.
    private static func waitForExit(_ p: Process, upTo limit: Duration) async {
        await Task.detached {
            let deadline = ContinuousClock.now + limit
            while p.isRunning, ContinuousClock.now < deadline { try? await Task.sleep(for: .milliseconds(50)) }
        }.value
    }

    /// A server left running by an earlier copy of the app that didn't get to stop it (a crash, a force quit). Only a
    /// process that is this app's server is stopped (isLeftover).
    private func stopLeftover() {
        guard let text = try? String(contentsOf: pidFile, encoding: .utf8), let pid = pid_t(text.trimmingCharacters(in: .whitespacesAndNewlines)) else { return }
        try? FileManager.default.removeItem(at: pidFile)
        guard kill(pid, 0) == 0 else { return }
        var buffer = [UInt8](repeating: 0, count: Int(MAXPATHLEN) * 4)
        let length = proc_pidpath(pid, &buffer, UInt32(buffer.count))
        let path = length > 0 ? String(decoding: buffer.prefix(Int(length)), as: UTF8.self) : nil
        var name = [CChar](repeating: 0, count: 64)
        let named = proc_name(pid, &name, UInt32(name.count)) > 0
        var info = proc_bsdinfo()
        let size = Int32(MemoryLayout<proc_bsdinfo>.size)
        guard proc_pidinfo(pid, PROC_PIDTBSDINFO, 0, &info, size) == size else { return }
        let parent = pid_t(info.pbi_ppid)
        guard Self.isLeftover(pid: pid, path: path, name: named ? String(decoding: name.prefix { $0 != 0 }.map { UInt8(bitPattern: $0) }, as: UTF8.self) : nil, parent: parent,
                              ours: Paths.server, me: getpid()) else { return }
        kill(pid, SIGTERM)
        for _ in 0..<40 where kill(pid, 0) == 0 { usleep(200_000) }
        if kill(pid, 0) == 0 { kill(pid, SIGKILL) }
    }

    /// Whether the process our pid file names is a server of ours: this copy's server, or, once its app has quit
    /// (the process belongs to launchd), the server of an earlier copy that an update or a reinstall replaced, whose
    /// executable now sits in the Trash or a temporary folder, or is gone. Never this app itself.
    nonisolated static func isLeftover(pid: pid_t, path: String?, name: String?, parent: pid_t, ours: URL, me: pid_t) -> Bool {
        guard pid != me, pid > 1 else { return false }
        let executable = ours.appendingPathComponent("Ollo")
        if let path, path == executable.path || path == executable.resolvingSymlinksInPath().path { return true }
        guard parent == 1 else { return false }
        if let path { return path.hasSuffix(".app/Contents/Resources/server/Ollo") }
        return name == "Ollo"
    }

    /// Whether nothing is listening on the port. Bound with SO_REUSEADDR, as the server binds it: connections the old
    /// server just closed linger for up to half a minute (TIME_WAIT), and without it they made a restart look like
    /// "another app is using the port".
    private static func portIsFree(_ port: Int) -> Bool {
        let fd = socket(AF_INET, SOCK_STREAM, 0)
        guard fd >= 0 else { return false }
        defer { close(fd) }
        var on: Int32 = 1
        setsockopt(fd, SOL_SOCKET, SO_REUSEADDR, &on, socklen_t(MemoryLayout<Int32>.size))
        var addr = sockaddr_in()
        addr.sin_family = sa_family_t(AF_INET)
        addr.sin_port = in_port_t(UInt16(port).bigEndian)
        addr.sin_addr.s_addr = inet_addr("127.0.0.1")
        return withUnsafePointer(to: &addr) {
            $0.withMemoryRebound(to: sockaddr.self, capacity: 1) { bind(fd, $0, socklen_t(MemoryLayout<sockaddr_in>.size)) == 0 }
        }
    }

    /// Transcription threads: the performance cores (the efficiency cores would slow every batch down).
    private static func performanceCores() -> Int {
        var n: Int32 = 0
        var size = MemoryLayout<Int32>.size
        if sysctlbyname("hw.perflevel0.physicalcpu", &n, &size, nil, 0) == 0, n > 0 { return Int(n) }
        return max(2, ProcessInfo.processInfo.activeProcessorCount / 2)
    }
}
