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

    /// The address git uses, or nil: an https address (any server: Gitea, GitHub…) as typed, with a token from the
    /// Keychain; an SSH address as typed; and `you/notes` or `github.com/you/notes` as GitHub's SSH address.
    static func address(_ text: String) -> String? {
        var t = text.trimmingCharacters(in: .whitespacesAndNewlines)
        if t.hasPrefix("git@") { return t.range(of: #"^git@[\w.-]+:[\w.-]+(/[\w.-]+)+$"#, options: .regularExpression) != nil ? t : nil }
        if t.hasPrefix("https://") {
            guard let url = URL(string: t), url.host != nil, url.user == nil, url.password == nil, url.pathComponents.count >= 3 else { return nil }
            return t.hasSuffix(".git") ? t : t + ".git"
        }
        for prefix in ["http://", "ssh://git@"] where t.hasPrefix(prefix) { t.removeFirst(prefix.count) }
        if t.hasPrefix("www.") { t.removeFirst(4) }
        if t.hasPrefix("github.com/") || t.hasPrefix("github.com:") { t.removeFirst("github.com/".count) }
        if t.hasSuffix("/") { t.removeLast() }
        if t.hasSuffix(".git") { t.removeLast(4) }
        let parts = t.split(separator: "/")
        guard parts.count == 2, parts.allSatisfy({ $0.range(of: #"^[\w.-]+$"#, options: .regularExpression) != nil }) else { return nil }
        return "git@github.com:\(parts[0])/\(parts[1]).git"
    }

    /// Whether git reaches this address over https (a user name and an access token, from the Keychain).
    static func isHTTPS(_ address: String) -> Bool { address.hasPrefix("https://") }

    /// The vault's own git settings for an https repo: only the macOS Keychain holds its credentials (whatever git
    /// uses elsewhere is reset for this repo), and each Keychain item is for this repo's path, not the whole server.
    private static func keychainOnly() async -> Result {
        for args in [["config", "--replace-all", "credential.helper", ""], ["config", "--add", "credential.helper", "osxkeychain"],
                     ["config", "credential.useHttpPath", "true"]] {
            let r = await git(args)
            guard r.ok else { return r }
        }
        return Result(ok: true, output: "")
    }

    /// The credential git asks the Keychain for, for one https address (protocol, host, path, and the rest).
    private static func credential(_ address: String, _ extra: String = "") -> String? {
        guard let url = URL(string: address), let host = url.host else { return nil }
        let path = url.path.hasPrefix("/") ? String(url.path.dropFirst()) : url.path
        return "protocol=https\nhost=\(host)\(url.port.map { ":\($0)" } ?? "")\npath=\(path)\n\(extra)\n"
    }

    /// Keeps a user name and access token for an https repo in the Keychain, through git's own helper: the token is
    /// piped to git, never in its arguments, its environment or a file.
    static func saveToken(_ address: String, user: String, token: String) async -> Result {
        let setup = await keychainOnly()
        guard setup.ok else { return setup }
        guard let entry = credential(address, "username=\(user)\npassword=\(token)\n") else { return Result(ok: false, output: "Not an https address.") }
        return await git(["credential", "approve"], input: entry)
    }

    /// Removes an https repo's token from the Keychain (a repo you stop syncing with).
    static func forgetToken(_ address: String) async {
        guard isHTTPS(address), let entry = credential(address) else { return }
        _ = await git(["credential", "reject"], input: entry)
    }

    /// Points the vault at `address` (making it a repo first if it isn't one), then checks the server answers.
    static func connect(_ address: String) async -> Result {
        try? FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true)
        if !FileManager.default.fileExists(atPath: folder.appendingPathComponent(".git").path) {
            let made = await git(["init", "-b", "main"])
            guard made.ok else { return made }
        }
        let old = await remote()
        let set = old == nil ? await git(["remote", "add", "origin", address]) : await git(["remote", "set-url", "origin", address])
        guard set.ok else { return set }
        // The old repo's token, if it had one, goes: nothing is kept for a repo the vault no longer syncs with.
        if let old, old != address { await forgetToken(old) }
        let checked = await check()
        guard checked.ok else { return checked }
        // The vault's main follows the new repo's main, when it has one (an empty repo gets it on the first sync).
        if await git(["fetch", "origin"], timeout: 60).ok, await git(["rev-parse", "--verify", "--quiet", "origin/main"]).ok {
            _ = await git(["branch", "-u", "origin/main"])
        }
        return checked
    }

    /// Whether the repo's server answers (and lets the key or token in).
    static func check() async -> Result {
        await git(["ls-remote", "--heads", "origin"], timeout: 45)
    }

    static func disconnect() async -> Result {
        if let old = await remote() { await forgetToken(old) }
        return await git(["remote", "remove", "origin"])
    }

    private static func git(_ args: [String], timeout: TimeInterval = 15, input: String? = nil) async -> Result {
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
            let stdin = Pipe()
            p.standardInput = input == nil ? FileHandle.nullDevice : stdin
            do { try p.run() } catch { return Result(ok: false, output: error.localizedDescription) }
            if let input {
                stdin.fileHandleForWriting.write(Data(input.utf8))
                try? stdin.fileHandleForWriting.close()
            }
            let killer = DispatchWorkItem { if p.isRunning { p.terminate() } }
            DispatchQueue.global().asyncAfter(deadline: .now() + timeout, execute: killer)
            let text = String(decoding: out.fileHandleForReading.readDataToEndOfFile(), as: UTF8.self)
            p.waitUntilExit()
            killer.cancel()
            return Result(ok: p.terminationStatus == 0, output: text.trimmingCharacters(in: .whitespacesAndNewlines))
        }.value
    }
}
