import Foundation

/// The notes and inbox sync (ops/mac/ollo-sync.sh, bundled in the app), run by the app every 30 seconds. With Ollo
/// on this Mac it runs against 127.0.0.1, and a LaunchAgent for a server (net.traxsharp.ollo.sync, if someone set one
/// up) is turned off so the two never send the same inbox or notes to different servers. With keys from a command, the
/// script runs the sync key's command itself (OLLO_SYNC_KEY_COMMAND), only on a run that has something to send, and
/// with a server that LaunchAgent, where there is one, is the job; from any other source the app hands the key over
/// on the script's stdin.
@MainActor
final class SyncJob {
    static let label = "net.traxsharp.ollo.sync"
    static let plist = FileManager.default.homeDirectoryForCurrentUser.appendingPathComponent("Library/LaunchAgents/\(label).plist")

    /// The Ollo the job talks to: this Mac's, or a server's when the app runs the job for it.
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
        // With a command, the script runs it itself, only on a run with something to send. From any other source the
        // app hands the key over through a pipe on the script's stdin: never in the environment, the arguments or a file.
        if let command = Self.keyCommand(source: Keys.source, command: Config.keyCommand(.sync)) {
            launch(script, key: nil, command: command)
        } else {
            running = Process() // a run is starting: a second Sync now waits for it
            Task {
                // Never asks: a key that can't be read now (a locked Keychain, or none yet) waits for the next run.
                let key = try? await Keys.read(.sync, asking: false)
                self.running = nil
                guard let key else { return }
                self.launch(script, key: key, command: nil)
            }
        }
    }

    /// The sync key's command, when the script should run it: the command source, with one set. Without one (on
    /// this Mac, before the commands are set) the app holds keys made fresh and hands the key over instead.
    static func keyCommand(source: KeySource, command: String?) -> String? {
        guard source == .command, let command = command?.trimmingCharacters(in: .whitespacesAndNewlines), !command.isEmpty else { return nil }
        return command
    }

    /// The script's environment: where Ollo is, and how it gets the sync key, one way only (the command, or stdin).
    static func environment(url: URL, home: String, keyCommand: String?) -> [String: String] {
        var env = [
            "HOME": home,
            "PATH": "/usr/bin:/bin:/usr/sbin:/sbin:/opt/homebrew/bin:/usr/local/bin",
            "OLLO_URL": url.appendingPathComponent("trax/graphql").absoluteString,
            "LANG": "en_US.UTF-8",
        ]
        if let keyCommand { env["OLLO_SYNC_KEY_COMMAND"] = keyCommand } else { env["OLLO_SYNC_KEY_STDIN"] = "1" }
        return env
    }

    private func launch(_ script: URL, key: String?, command: String?) {
        let p = Process()
        p.executableURL = URL(fileURLWithPath: "/bin/bash")
        p.arguments = [script.path]
        p.environment = Self.environment(url: url, home: FileManager.default.homeDirectoryForCurrentUser.path, keyCommand: command)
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

    // MARK: The LaunchAgent (the job for a server, set up by hand)

    /// Whether a server's job is the LaunchAgent: only with keys from a command (the script reads the key itself, so
    /// it runs without the app), and only where one was set up. Otherwise the app runs the job.
    static func usesAgent(mode: Mode, keyCommand: String?, agentInstalled: Bool) -> Bool {
        mode == .remote && keyCommand != nil && agentInstalled
    }

    static var agentInstalled: Bool { FileManager.default.fileExists(atPath: plist.path) }

    /// The LaunchAgent's environment with the sync key's command in it, in place of any other way to the key (a
    /// 1Password item from before, stdin, a file).
    static func agentEnvironment(_ env: [String: String], keyCommand: String) -> [String: String] {
        var new = env
        for old in ["OLLO_SYNC_KEY_REF", "OLLO_SYNC_KEY_STDIN", "OLLO_SYNC_KEY_FILE"] { new[old] = nil }
        new["OLLO_SYNC_KEY_COMMAND"] = keyCommand
        return new
    }

    /// Writes the sync key's command into the LaunchAgent, and loads it again if that changed anything.
    static func updateAgent(keyCommand: String) {
        guard let dict = NSMutableDictionary(contentsOf: plist) else { return }
        let env = dict["EnvironmentVariables"] as? [String: String] ?? [:]
        let new = agentEnvironment(env, keyCommand: keyCommand)
        guard new != env else { return }
        dict["EnvironmentVariables"] = new
        guard let data = try? PropertyListSerialization.data(fromPropertyList: dict, format: .xml, options: 0),
              (try? data.write(to: plist, options: .atomic)) != nil else { return }
        if agentLoaded {
            _ = launchctl(["bootout", "\(domain)/\(label)"])
            _ = launchctl(["bootstrap", domain, plist.path])
        }
    }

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
