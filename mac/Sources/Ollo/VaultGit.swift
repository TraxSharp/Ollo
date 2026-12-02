import Foundation

/// The notes vault's link to its git repo (~/Ollo/notes is a git repo; the sync job commits, pulls and pushes it),
/// set up from Settings → Notes & Sync instead of a terminal: which repo it syncs with, connecting one, and checking
/// it answers. Any git server: over https with an access token in the Keychain, or over SSH with your own SSH setup
/// (an SSH agent, a password manager's say, may ask to use the key, as for any git push).
struct VaultGit: Sendable {
    /// The vault: a git repo of its own. git never looks above it, so a repo around it (dotfiles in your home
    /// folder, say) is never used in its place.
    let folder: URL
    /// Added to git's environment (the tests give git a configuration of their own).
    var environment: [String: String] = [:]
    /// The credential helper that keeps an https repo's token: the macOS Keychain.
    var helper = "osxkeychain"

    static let notes = VaultGit(folder: Storage.notes)

    struct Result: Sendable {
        let ok: Bool
        let output: String
    }

    private var isRepo: Bool { FileManager.default.fileExists(atPath: folder.appendingPathComponent(".git").path) }

    /// The repo it syncs with, or nil (also while the vault isn't a repo yet).
    func remote() async -> String? {
        guard isRepo else { return nil }
        let r = await git(["remote", "get-url", "origin"])
        return r.ok && !r.output.isEmpty ? r.output : nil
    }

    /// Whether git reaches this address over https (a user name and an access token, from the Keychain).
    static func isHTTPS(_ address: String) -> Bool { address.hasPrefix("https://") }

    /// The vault's own git settings for an https repo: only the Keychain holds its credentials (whatever git uses
    /// elsewhere is reset for this repo), and each Keychain item is for this repo's path, not the whole server.
    private func keychainOnly() async -> Result {
        for args in [["config", "--replace-all", "credential.helper", ""], ["config", "--add", "credential.helper", helper],
                     ["config", "credential.useHttpPath", "true"]] {
            let r = await git(args)
            guard r.ok else { return r }
        }
        return Result(ok: true, output: "")
    }

    /// Whether the vault's credentials are the app's own (keychainOnly): only then is a token ever removed, so a
    /// login kept for the whole server (git's own osxkeychain, for every repo there) is never touched.
    func ownsCredential() async -> Bool {
        guard isRepo else { return false }
        let helpers = await git(["config", "--local", "--get-all", "credential.helper"], trim: false)
        let lines = helpers.output.split(separator: "\n", omittingEmptySubsequences: false).dropLast().map(String.init)
        guard helpers.ok, lines == ["", helper] else { return false }
        return await git(["config", "--local", "--get", "credential.useHttpPath"]).output == "true"
    }

    /// Keeps a user name and access token for an https repo in the Keychain, through git's own helper: the token is
    /// piped to git, never in its arguments, its environment or a file.
    private func saveToken(_ address: String, user: String, token: String) async -> Result {
        let setup = await keychainOnly()
        guard setup.ok else { return setup }
        guard let entry = Self.credential(address, "username=\(user)\npassword=\(token)\n") else { return Result(ok: false, output: "Not an https address.") }
        return await git(["credential", "approve"], input: entry)
    }

    /// Removes an https repo's token from the Keychain (a repo you stop syncing with), when the app saved it.
    /// Whether it did.
    @discardableResult
    func forgetToken(_ address: String) async -> Bool {
        guard Self.isHTTPS(address), let entry = Self.credential(address), await ownsCredential() else { return false }
        return await git(["credential", "reject"], input: entry).ok
    }

    /// What the Connect a Repo dialog says: how to connect, and plainly what goes to the repo and stays there.
    static let connectText = """
    Each meeting's note contains its full transcript, and Ollo pushes every note to the repo by itself. Anyone with access to the repo can read every transcript. A discarded meeting's note is deleted from the folder, but it stays in the repo's git history until you rewrite that history yourself.

    Paste the address of a private repo: an empty one, or one that already holds your notes (from another Mac): the first sync merges the two.
    • https (Gitea, GitHub…): also a user name and an access token with read and write access to repositories. The token is kept in this Mac's Keychain for this repo only, and your SSH keys aren't used.
    • SSH (ssh://… or user@host:…): git uses your SSH key, and no token is needed. The first time, git trusts the server's host key.
    """

    /// Points the vault at `address` (making it a repo first if it isn't one, and keeping the token of an https repo),
    /// then checks the server answers.
    func connect(_ address: String, user: String? = nil, token: String? = nil) async -> Result {
        try? FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true)
        if !isRepo {
            let made = await git(["init", "-b", "main"])
            guard made.ok else { return made }
        }
        let old = await remote()
        // Decided before this repo's token changes the vault's settings: a login the app didn't save stays.
        var forgetOld = false
        if let old, old != address, Self.isHTTPS(old) { forgetOld = await ownsCredential() }
        if let user, let token, Self.isHTTPS(address) {
            let saved = await saveToken(address, user: user, token: token)
            guard saved.ok else { return saved }
        }
        let set = old == nil ? await git(["remote", "add", "origin", address]) : await git(["remote", "set-url", "origin", address])
        guard set.ok else { return set }
        // The old repo's token, if the app kept one, goes: nothing is kept for a repo the vault no longer syncs with.
        if forgetOld, let old, let entry = Self.credential(old) { _ = await git(["credential", "reject"], input: entry) }
        let checked = await check()
        guard checked.ok else { return checked }
        await followMain()
        return checked
    }

    /// The vault's main follows the repo's main, when it has one (an empty repo gets it on the first sync). A vault
    /// with nothing committed yet starts from the repo's history, keeping its own files; if that would overwrite a
    /// file here, the vault is left as it is and the sync merges the two.
    private func followMain() async {
        guard await git(["fetch", "origin"], timeout: 60).ok, await git(["rev-parse", "--verify", "--quiet", "origin/main"]).ok else { return }
        if await git(["rev-parse", "--verify", "--quiet", "HEAD"]).ok {
            _ = await git(["branch", "-u", "origin/main"])
        } else {
            _ = await git(["checkout", "-B", "main", "--track", "origin/main"])
        }
    }

    /// Whether the repo's server answers (and lets the key or token in).
    func check() async -> Result {
        await git(["ls-remote", "--heads", "origin"], timeout: 45)
    }

    func disconnect() async -> Result {
        guard let old = await remote() else { return Result(ok: true, output: "") }
        await forgetToken(old)
        return await git(["remote", "remove", "origin"])
    }

    private func git(_ args: [String], timeout: TimeInterval = 15, input: String? = nil, trim: Bool = true) async -> Result {
        let base = ProcessInfo.processInfo.environment
        var ssh: String?
        // A command that may reach the server over SSH keeps the SSH command you set for git (core.sshCommand).
        if let command = args.first, ["fetch", "ls-remote", "pull", "push"].contains(command) {
            let configured = await run(["config", "--get", "core.sshCommand"], env: Self.environment(base: base, folder: folder, extra: environment))
            ssh = configured.ok && !configured.output.isEmpty ? configured.output : nil
        }
        let env = Self.environment(base: base, folder: folder, extra: environment, sshCommand: ssh)
        return await run(args, env: env, timeout: timeout, input: input, trim: trim)
    }

    private func run(_ args: [String], env: [String: String], timeout: TimeInterval = 15, input: String? = nil, trim: Bool = true) async -> Result {
        let folder = folder
        return await Task.detached {
            let p = Process()
            p.executableURL = URL(fileURLWithPath: "/usr/bin/git")
            p.arguments = ["-C", folder.path] + args
            p.environment = env
            let out = Pipe()
            p.standardOutput = out
            p.standardError = out
            let stdin = Pipe()
            p.standardInput = input == nil ? FileHandle.nullDevice : stdin
            do { try p.run() } catch { return Result(ok: false, output: error.localizedDescription) }
            if let input {
                ChildInput.send(input, to: stdin)
            }
            let killer = DispatchWorkItem { if p.isRunning { p.terminate() } }
            DispatchQueue.global().asyncAfter(deadline: .now() + timeout, execute: killer)
            let text = String(decoding: out.fileHandleForReading.readDataToEndOfFile(), as: UTF8.self)
            p.waitUntilExit()
            killer.cancel()
            return Result(ok: p.terminationStatus == 0, output: trim ? text.trimmingCharacters(in: .whitespacesAndNewlines) : text)
        }.value
    }

    /// git's environment: never a prompt (there is no terminal to answer it), never a repo above the vault, and a
    /// server reached over SSH for the first time is trusted from then on (as `ssh` asks you to the first time); a
    /// server whose key changed is still refused. Your own SSH command (GIT_SSH_COMMAND, or `sshCommand`, the
    /// configured core.sshCommand) is kept, with that option added; a GIT_SSH program is left as it is.
    static func environment(base: [String: String], folder: URL, extra: [String: String], sshCommand: String? = nil) -> [String: String] {
        var env = base
        env["GIT_TERMINAL_PROMPT"] = "0"
        env["GIT_CEILING_DIRECTORIES"] = folder.deletingLastPathComponent().path
        let own = [base["GIT_SSH_COMMAND"], sshCommand].compactMap { $0?.trimmingCharacters(in: .whitespaces) }.first { !$0.isEmpty }
        if let own {
            env["GIT_SSH_COMMAND"] = own + " -o StrictHostKeyChecking=accept-new"
        } else if base["GIT_SSH"]?.isEmpty ?? true {
            env["GIT_SSH_COMMAND"] = "ssh -o StrictHostKeyChecking=accept-new"
        }
        return env.merging(extra) { $1 }
    }
}

// MARK: - Addresses, in words

extension VaultGit {
    /// The address git uses, or nil: an https address (any server: Gitea, GitHub…) as typed, with a token from the
    /// Keychain; an SSH address as typed (`ssh://[user@]host[:port]/path`, or `user@host:path`); and `you/notes` or
    /// `github.com/you/notes` as GitHub's SSH address.
    static func address(_ text: String) -> String? {
        var t = text.trimmingCharacters(in: .whitespacesAndNewlines)
        while t.hasSuffix("/") { t.removeLast() }
        if t.hasPrefix("https://") {
            guard let url = URL(string: t), url.host != nil, url.user == nil, url.password == nil, url.pathComponents.count >= 3 else { return nil }
            return t.hasSuffix(".git") ? t : t + ".git"
        }
        if t.hasPrefix("ssh://") { return sshURL(t) }
        if t.range(of: #"^[A-Za-z0-9_][\w.-]*@[A-Za-z0-9_][\w.-]*:[\w./~-]+$"#, options: .regularExpression) != nil { return t }
        if t.hasPrefix("http://") { t.removeFirst("http://".count) }
        if t.hasPrefix("www.") { t.removeFirst(4) }
        if t.hasPrefix("github.com/") || t.hasPrefix("github.com:") { t.removeFirst("github.com/".count) }
        if t.hasSuffix(".git") { t.removeLast(4) }
        let parts = t.split(separator: "/")
        guard parts.count == 2, parts.allSatisfy({ $0.range(of: #"^[\w.-]+$"#, options: .regularExpression) != nil }) else { return nil }
        return "git@github.com:\(parts[0])/\(parts[1]).git"
    }

    /// `ssh://[user@]host[:port]/path`, as typed, when it is one (no password; a host and a path).
    private static func sshURL(_ t: String) -> String? {
        let name = #"^[A-Za-z0-9_][\w.-]*$"#
        guard let parts = URLComponents(string: t), parts.password == nil,
              let host = parts.host, host.range(of: name, options: .regularExpression) != nil,
              parts.user.map({ $0.range(of: name, options: .regularExpression) != nil }) ?? true,
              parts.path.range(of: #"^/[\w.~-][\w./~-]*$"#, options: .regularExpression) != nil else { return nil }
        return t
    }

    /// A remote as Settings shows it: without any `user[:password]@` in a URL (a token typed into a remote by hand
    /// stays in git's config). An SSH `user@host:path` is shown as it is: that user is not a secret.
    static func display(_ remote: String) -> String {
        guard let scheme = remote.range(of: "://") else { return remote }
        let rest = remote[scheme.upperBound...]
        let authority = rest.prefix { $0 != "/" }
        guard let at = authority.lastIndex(of: "@") else { return remote }
        return String(remote[..<scheme.upperBound] + rest[rest.index(after: at)...])
    }

    /// The credential git asks the Keychain for, for one https address (protocol, host, path, and the rest).
    static func credential(_ address: String, _ extra: String = "") -> String? {
        guard let url = URL(string: address), let host = url.host else { return nil }
        let path = url.path.hasPrefix("/") ? String(url.path.dropFirst()) : url.path
        return "protocol=https\nhost=\(host)\(url.port.map { ":\($0)" } ?? "")\npath=\(path)\n\(extra)\n"
    }

    /// What git's answer means, in plain words.
    static func explain(_ output: String) -> String {
        if output.contains("Host key verification failed") || output.contains("REMOTE HOST IDENTIFICATION HAS CHANGED") {
            return "The server's SSH host key isn't the one this Mac saw before, so git stopped. If the server was set up again, remove its old key with ssh-keygen -R and its name in Terminal, then press Check."
        }
        if output.contains("Permission denied") || output.contains("publickey") {
            return "The server didn't accept your SSH key. Add it to your account there (or turn on your password manager's SSH agent), then press Check."
        }
        if output.contains("Authentication failed") || output.contains("could not read Username") || output.contains("401") || output.contains("403") {
            return "The server didn't accept the user name and token. Make a new token with read and write access to repositories, then Change… and paste it."
        }
        if output.contains("not found") || output.contains("does not appear to be a git repository") {
            return "The server has no such repo, or this account can't see it. Check the address, and that the repo exists."
        }
        if output.contains("Could not resolve host") || output.contains("timed out") || output.contains("Failed to connect") {
            return "The server didn't answer. Is this Mac online (and on Tailscale, for a server there)?"
        }
        return "git said: \(output.isEmpty ? "nothing (it was stopped)" : output)"
    }
}
