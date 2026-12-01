import Foundation

/// The notes and inbox sync (ops/mac/ollo-sync.sh, bundled in the app). With a server, the LaunchAgent
/// net.traxsharp.ollo.sync runs it every 30 seconds. With Ollo on this Mac, the app runs it instead, against 127.0.0.1, and
/// the LaunchAgent is turned off so the two never send the same inbox or notes to different servers. With 1Password the
/// script reads the sync key with `op read` itself, only on a run that has something to send; from any other source
/// the app hands it over on the script's stdin.
@MainActor
final class SyncJob {
    static let label = "net.traxsharp.ollo.sync"
    static let plist = FileManager.default.homeDirectoryForCurrentUser.appendingPathComponent("Library/LaunchAgents/\(label).plist")

    /// The Ollo the job talks to: this Mac's, or a server's when the app runs the job for it (keys not in 1Password).
    var url: URL = Config.localURL
    private var timer: Timer?
    private var running: Process?
    private var again = false
    /// Stopped because its server went down, to start again when the server is back.
    private var paused = false

    func start(url: URL = Config.localURL) {
        stop()
        self.url = url
        timer = Timer.scheduledTimer(withTimeInterval: 30, repeats: true) { _ in
            MainActor.assumeIsolated { self.runNow() }
        }
        runNow()
    }

    func stop() {
        timer?.invalidate()
        timer = nil
        paused = false
    }

    /// The server it talks to stopped: no run sends the key to that address until the server is back, since
    /// meanwhile something else could be answering there.
    func serverDown() {
        guard isActive else { return }
        stop()
        paused = true
    }

    /// The server is back: a job stopped by serverDown starts again.
    func serverUp() {
        guard paused else { return }
        start(url: url)
    }

    /// The server couldn't be brought back: the job stays off until Ollo starts it again.
    func serverFailed() { paused = false }

    /// Whether the app runs the job (started, and not stopped).
    var isActive: Bool { timer != nil }

    /// One run now (also after Sync now, so it doesn't wait for the next tick). A run already going is never doubled.
    func runNow() {
        guard running == nil else { again = true; return }
        guard let script = Bundle.main.url(forResource: "ollo-sync", withExtension: "sh") else { return }
        // With 1Password the script reads the sync key itself (`op read`), only on a run with something to send.
        // From any other source the app hands it over through a pipe on the script's stdin: never in the
        // environment, the arguments or a file.
        if Keys.source == .onePassword {
            guard Config.syncKeyRef != nil else { return } // no item set yet: Settings says so
            launch(script, key: nil)
        } else {
            running = Process() // a run is starting: a second Sync now waits for it
            Task {
                // Never asks: a key that can't be read now (a locked Keychain, or none yet) waits for the next run.
                let key = try? await Keys.read(.sync, asking: false)
                self.running = nil
                guard let key else { return }
                self.launch(script, key: key)
            }
        }
    }

    private func launch(_ script: URL, key: String?) {
        let p = Process()
        p.executableURL = URL(fileURLWithPath: "/bin/bash")
        p.arguments = [script.path]
        p.environment = [
            "HOME": FileManager.default.homeDirectoryForCurrentUser.path,
            "PATH": "/usr/bin:/bin:/usr/sbin:/sbin:/opt/homebrew/bin:/usr/local/bin",
            "OLLO_URL": url.appendingPathComponent("trax/graphql").absoluteString,
            "OLLO_SYNC_KEY_REF": Config.syncKeyRef ?? "",
            "OLLO_SYNC_KEY_STDIN": key == nil ? "0" : "1",
            "LANG": "en_US.UTF-8",
        ]
        let log = Paths.log("sync.log")
        p.standardOutput = log
        p.standardError = log
        let pipe = Pipe()
        p.standardInput = key == nil ? FileHandle.nullDevice : pipe
        p.terminationHandler = { _ in
            Task { @MainActor in
                self.running = nil
                if self.again { self.again = false; self.runNow() }
            }
        }
        running = p
        do { try p.run() } catch { running = nil; return }
        if let key {
            pipe.fileHandleForWriting.write(Data((key + "\n").utf8))
            try? pipe.fileHandleForWriting.close()
        }
    }

    /// The sync job remembers which vault notes it has offered each copy of Ollo for import
    /// (~/Ollo/.sync/imported); forgetting that offers every note again, and the app brings back what it lacks.
    static func forgetImports() {
        let folder = FileManager.default.homeDirectoryForCurrentUser.appendingPathComponent("Ollo/.sync/imported", isDirectory: true)
        try? FileManager.default.removeItem(at: folder)
    }

    /// The LaunchAgent's copy of the script, kept the same as the app's, so a server's job learns what the app's
    /// does (importing notes, say) without installing it again.
    static func refreshAgentScript() {
        let copy = Paths.support.appendingPathComponent("ollo-sync.sh")
        guard FileManager.default.fileExists(atPath: plist.path),
              let bundled = Bundle.main.url(forResource: "ollo-sync", withExtension: "sh"),
              let new = try? Data(contentsOf: bundled), (try? Data(contentsOf: copy)) != new else { return }
        let temp = copy.appendingPathExtension("new")
        guard (try? new.write(to: temp)) != nil else { return }
        _ = try? FileManager.default.setAttributes([.posixPermissions: 0o755], ofItemAtPath: temp.path)
        _ = try? FileManager.default.replaceItemAt(copy, withItemAt: temp)
    }

    /// Runs the LaunchAgent now instead of at its next 30-second tick.
    static func kickAgent() {
        _ = launchctl(["kickstart", "\(domain)/\(label)"])
    }

    // MARK: The LaunchAgent (the job for a server)

    private static var domain: String { "gui/\(getuid())" }

    /// Whether the LaunchAgent is installed and running right now.
    static var agentLoaded: Bool {
        FileManager.default.fileExists(atPath: plist.path) && launchctl(["print", "\(domain)/\(label)"]) == 0
    }

    /// Turns the LaunchAgent off, and keeps it off across logins (`launchctl disable`). Its files stay.
    static func disableAgent() {
        _ = launchctl(["disable", "\(domain)/\(label)"])
        _ = launchctl(["bootout", "\(domain)/\(label)"])
    }

    /// Turns it back on, for a server.
    static func enableAgent() {
        guard FileManager.default.fileExists(atPath: plist.path) else { return }
        _ = launchctl(["enable", "\(domain)/\(label)"])
        _ = launchctl(["bootstrap", domain, plist.path])
    }

    @discardableResult
    private static func launchctl(_ args: [String]) -> Int32 {
        let p = Process()
        p.executableURL = URL(fileURLWithPath: "/bin/launchctl")
        p.arguments = args
        p.standardOutput = FileHandle.nullDevice
        p.standardError = FileHandle.nullDevice
        do { try p.run() } catch { return -1 }
        p.waitUntilExit()
        return p.terminationStatus
    }
}
