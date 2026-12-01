import Foundation

/// The notes vault's link to GitHub (~/Ollo/notes is a git repo; the sync job commits, pulls and pushes it), set
/// up from Settings → Notes & Sync instead of a terminal: which repo it syncs with, connecting one, and checking it
/// answers. git uses your own SSH setup (1Password asks to use the key, as for any git push).
enum VaultGit {
    static var folder: URL { Storage.notes }

    struct Result {
        let ok: Bool
        let output: String
    }

    /// The repo it syncs with, or nil.
    static func remote() async -> String? {
        let r = await git(["remote", "get-url", "origin"])
        return r.ok && !r.output.isEmpty ? r.output : nil
    }

    /// `you/notes`, `github.com/you/notes`, an https or an SSH address: the SSH address git uses, or nil.
    static func address(_ text: String) -> String? {
        var t = text.trimmingCharacters(in: .whitespacesAndNewlines)
        if t.hasPrefix("git@") { return t.range(of: #"^git@[\w.-]+:[\w.-]+/[\w.-]+$"#, options: .regularExpression) != nil ? t : nil }
        for prefix in ["https://", "http://", "ssh://git@"] where t.hasPrefix(prefix) { t.removeFirst(prefix.count) }
        if t.hasPrefix("www.") { t.removeFirst(4) }
        if t.hasPrefix("github.com/") || t.hasPrefix("github.com:") { t.removeFirst("github.com/".count) }
        if t.hasSuffix("/") { t.removeLast() }
        if t.hasSuffix(".git") { t.removeLast(4) }
        let parts = t.split(separator: "/")
        guard parts.count == 2, parts.allSatisfy({ $0.range(of: #"^[\w.-]+$"#, options: .regularExpression) != nil }) else { return nil }
        return "git@github.com:\(parts[0])/\(parts[1]).git"
    }

    /// Points the vault at `address` (making it a repo first if it isn't one), then checks GitHub answers.
    static func connect(_ address: String) async -> Result {
        try? FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true)
        if !FileManager.default.fileExists(atPath: folder.appendingPathComponent(".git").path) {
            let made = await git(["init", "-b", "main"])
            guard made.ok else { return made }
        }
        let set = await remote() == nil ? await git(["remote", "add", "origin", address]) : await git(["remote", "set-url", "origin", address])
        guard set.ok else { return set }
        return await check()
    }

    /// Whether GitHub answers for the repo (and lets your key in).
    static func check() async -> Result {
        await git(["ls-remote", "--heads", "origin"], timeout: 45)
    }

    static func disconnect() async -> Result {
        await git(["remote", "remove", "origin"])
    }

    private static func git(_ args: [String], timeout: TimeInterval = 15) async -> Result {
        await Task.detached {
            let p = Process()
            p.executableURL = URL(fileURLWithPath: "/usr/bin/git")
            p.arguments = ["-C", folder.path] + args
            var env = ProcessInfo.processInfo.environment
            env["GIT_TERMINAL_PROMPT"] = "0"
            p.environment = env
            let out = Pipe()
            p.standardOutput = out
            p.standardError = out
            p.standardInput = FileHandle.nullDevice
            do { try p.run() } catch { return Result(ok: false, output: error.localizedDescription) }
            let killer = DispatchWorkItem { if p.isRunning { p.terminate() } }
            DispatchQueue.global().asyncAfter(deadline: .now() + timeout, execute: killer)
            let text = String(decoding: out.fileHandleForReading.readDataToEndOfFile(), as: UTF8.self)
            p.waitUntilExit()
            killer.cancel()
            return Result(ok: p.terminationStatus == 0, output: text.trimmingCharacters(in: .whitespacesAndNewlines))
        }.value
    }
}
