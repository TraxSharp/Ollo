import Foundation
import Testing
@testable import Ollo

/// Stopping and restarting the server, with stand-in processes and a pid file of the test's own.
@MainActor @Suite struct LocalServerTests {
    let pidFile = FileManager.default.temporaryDirectory.appendingPathComponent("ollo-test-\(UUID().uuidString).pid")

    /// A process that ignores SIGTERM, as a server busy finishing a summary can take longer than its grace.
    func stubborn() -> Process {
        let p = Process()
        p.executableURL = URL(fileURLWithPath: "/bin/sh")
        p.arguments = ["-c", "trap '' TERM; while :; do sleep 0.05; done"]
        return p
    }

    func server() -> LocalServer {
        let s = LocalServer(pidFile: pidFile)
        s.grace = .milliseconds(600)
        return s
    }

    @Test func aCancelledStopStillGivesTheServerItsGraceThenWaitsForItToEnd() async throws {
        let s = server()
        let p = stubborn()
        try s.track(p, userKey: "u", syncKey: "s")
        try await Task.sleep(for: .milliseconds(100)) // the shell has set its trap

        let began = ContinuousClock.now
        let stopping = Task { await s.stop() }
        stopping.cancel()
        await stopping.value

        #expect(ContinuousClock.now - began >= .milliseconds(500))
        #expect(!p.isRunning)
        #expect(!s.isRunning)
    }

    @Test func anOldServerEndingLateLeavesTheNewOneAlone() async throws {
        let s = server()
        var failures = 0
        s.onFailure = { _, _ in failures += 1 }
        let old = stubborn()
        try s.track(old, userKey: "u", syncKey: "s")
        await s.stop()
        let new = Process()
        new.executableURL = URL(fileURLWithPath: "/bin/sleep")
        new.arguments = ["30"]
        try s.track(new, userKey: "u", syncKey: "s")
        defer { new.terminate() }

        s.ended(old, status: 9, userKey: "u", syncKey: "s")

        #expect(s.isRunning)
        #expect(try String(contentsOf: pidFile, encoding: .utf8) == "\(new.processIdentifier)")
        try await Task.sleep(for: .milliseconds(100))
        #expect(failures == 0)
    }

    @Test func aServerThatStopsOnItsOwnSaysSoAtOnce() async throws {
        let s = server()
        var stopped = 0
        s.onStopped = { stopped += 1 }
        let p = Process()
        p.executableURL = URL(fileURLWithPath: "/usr/bin/true")
        try s.track(p, userKey: "u", syncKey: "s")
        p.waitUntilExit()
        s.ended(p, status: 0, userKey: "u", syncKey: "s")
        #expect(stopped == 1)
        await s.stop() // no restart is left waiting
    }

    @Test func aServerStoppedOnPurposeIsntReported() async throws {
        let s = server()
        var stopped = 0
        s.onStopped = { stopped += 1 }
        try s.track(stubborn(), userKey: "u", syncKey: "s")
        await s.stop()
        try await Task.sleep(for: .milliseconds(100))
        #expect(stopped == 0)
    }

    @Test func aCancelledStartLaunchesNothing() async throws {
        let s = server()
        let starting = Task { try await s.start(userKey: "u", syncKey: "s") }
        starting.cancel()
        await #expect(throws: CancellationError.self) { try await starting.value }
        #expect(!s.isRunning)
    }
}

/// Which process a pid file names is ours to stop: this app's server, or one an earlier copy left running after an
/// update replaced the app (its executable moved to the Trash or deleted).
@Suite struct LeftoverServerTests {
    let ours = URL(fileURLWithPath: "/Applications/Ollo.app/Contents/Resources/server", isDirectory: true)

    func leftover(path: String?, name: String? = "Ollo", parent: pid_t = 1, pid: pid_t = 4242) -> Bool {
        LocalServer.isLeftover(pid: pid, path: path, name: name, parent: parent, ours: ours, me: 77)
    }

    @Test func thisAppsServer() {
        #expect(leftover(path: "/Applications/Ollo.app/Contents/Resources/server/Ollo", parent: 300))
    }

    @Test func aServerFromACopyThatWasReplaced() {
        #expect(leftover(path: "/Users/someone/.Trash/Ollo.app/Contents/Resources/server/Ollo"))
        #expect(leftover(path: "/private/var/folders/x/T/Ollo.app/Contents/Resources/server/Ollo"))
        #expect(leftover(path: nil)) // its executable is gone
    }

    @Test func notAnythingElse() {
        #expect(!leftover(path: "/usr/bin/python3"))
        #expect(!leftover(path: nil, name: "python3"))
        #expect(!leftover(path: "/Applications/Ollo.app/Contents/MacOS/Ollo"))
        // Another copy's server that is still owned by that copy is left alone.
        #expect(!leftover(path: "/Users/someone/Desktop/Ollo.app/Contents/Resources/server/Ollo", parent: 300))
        #expect(!leftover(path: nil, parent: 300))
        // Never this app itself (its pid reused).
        #expect(!leftover(path: "/Applications/Ollo.app/Contents/Resources/server/Ollo", pid: 77))
    }
}
