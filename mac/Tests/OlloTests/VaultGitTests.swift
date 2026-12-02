import Foundation
import Testing
@testable import Ollo

/// The addresses Settings → Notes & Sync accepts, and what it shows.
@Suite struct VaultGitAddressTests {
    @Test func acceptsSSHOnAnyServerAndPort() {
        for typed in ["ssh://git@git.example.com:2222/you/notes.git", "ssh://git.example.com/srv/git/notes.git",
                      "deploy@git.example.com:you/notes.git", "git@github.com:you/notes", "git@git.example.com:/srv/notes.git"] {
            #expect(VaultGit.address(typed) == typed, "\(typed)")
        }
        #expect(VaultGit.address("  ssh://git@git.example.com:2222/you/notes.git/ ") == "ssh://git@git.example.com:2222/you/notes.git")
    }

    @Test func httpsGetsDotGitOnce() {
        #expect(VaultGit.address("https://git.example.com/you/notes/") == "https://git.example.com/you/notes.git")
        #expect(VaultGit.address("https://git.example.com/you/notes") == "https://git.example.com/you/notes.git")
        #expect(VaultGit.address("https://git.example.com/you/notes.git") == "https://git.example.com/you/notes.git")
    }

    @Test func githubShorthands() {
        #expect(VaultGit.address("you/notes") == "git@github.com:you/notes.git")
        #expect(VaultGit.address("github.com/you/notes/") == "git@github.com:you/notes.git")
    }

    @Test func refusesWhatIsntARepo() {
        for typed in ["https://me:token@git.example.com/you/notes", "ssh://me:secret@git.example.com/you/notes", "ssh://git.example.com",
                      "ssh://git.example.com/", "-oProxyCommand=x@host:notes", "git@-oProxyCommand=x:notes", "ftp://git.example.com/you/notes",
                      "notes", "https://git.example.com/notes"] {
            #expect(VaultGit.address(typed) == nil, "\(typed)")
        }
    }

    @Test func showsRemotesWithoutCredentials() {
        #expect(VaultGit.display("https://me:ghp_secret@github.com/me/notes.git") == "https://github.com/me/notes.git")
        #expect(VaultGit.display("https://token@git.example.com:3000/me/notes.git") == "https://git.example.com:3000/me/notes.git")
        #expect(VaultGit.display("ssh://git@git.example.com:2222/me/notes.git") == "ssh://git.example.com:2222/me/notes.git")
        #expect(VaultGit.display("git@github.com:me/notes.git") == "git@github.com:me/notes.git")
        #expect(VaultGit.display("/srv/git/notes.git") == "/srv/git/notes.git")
    }

    @Test func explainsAnUntrustedHostKey() {
        let said = VaultGit.explain("Host key verification failed.\nfatal: Could not read from remote repository.")
        #expect(said.contains("host key"))
        #expect(!said.hasPrefix("git said"))
    }

    @Test func gitRunsWithinTheVaultAndTrustsNewHostsOnce() {
        let folder = URL(fileURLWithPath: "/Users/someone/Ollo/notes")
        let env = VaultGit.environment(base: ["PATH": "/usr/bin"], folder: folder, extra: [:])
        #expect(env["GIT_CEILING_DIRECTORIES"] == "/Users/someone/Ollo")
        #expect(env["GIT_SSH_COMMAND"] == "ssh -o StrictHostKeyChecking=accept-new")
        #expect(env["GIT_TERMINAL_PROMPT"] == "0")
        #expect(env["PATH"] == "/usr/bin")
    }

    @Test func keepsYourOwnSSHCommand() {
        let folder = URL(fileURLWithPath: "/Users/someone/Ollo/notes")
        let configured = VaultGit.environment(base: [:], folder: folder, extra: [:], sshCommand: "ssh -i ~/.ssh/deploy_key")
        #expect(configured["GIT_SSH_COMMAND"] == "ssh -i ~/.ssh/deploy_key -o StrictHostKeyChecking=accept-new")
        let inherited = VaultGit.environment(base: ["GIT_SSH_COMMAND": "ssh -F ~/.ssh/other"], folder: folder, extra: [:], sshCommand: "ssh -i k")
        #expect(inherited["GIT_SSH_COMMAND"] == "ssh -F ~/.ssh/other -o StrictHostKeyChecking=accept-new")
        let program = VaultGit.environment(base: ["GIT_SSH": "/usr/local/bin/my-ssh"], folder: folder, extra: [:])
        #expect(program["GIT_SSH_COMMAND"] == nil)
        #expect(program["GIT_SSH"] == "/usr/local/bin/my-ssh")
    }
}

/// Real git against temporary folders. Each test has its own HOME and global config and no system config, and its
/// credential helper is a script that only writes down what it is asked: the Keychain is never reached.
@Suite struct VaultGitRepoTests {
    let root: URL
    let log: URL
    let env: [String: String]
    let helper: String

    init() throws {
        root = FileManager.default.temporaryDirectory.appendingPathComponent("ollo-vaultgit-\(UUID().uuidString)", isDirectory: true)
            .resolvingSymlinksInPath()
        try FileManager.default.createDirectory(at: root.appendingPathComponent("home"), withIntermediateDirectories: true)
        log = root.appendingPathComponent("helper.log")
        let global = root.appendingPathComponent("gitconfig")
        try "[user]\n\tname = Test\n\temail = test@example.com\n[init]\n\tdefaultBranch = main\n".write(to: global, atomically: true, encoding: .utf8)
        env = ["HOME": root.appendingPathComponent("home").path, "GIT_CONFIG_GLOBAL": global.path, "GIT_CONFIG_NOSYSTEM": "1",
               "GIT_ASKPASS": "/usr/bin/false", "SSH_ASKPASS": "/usr/bin/false"]
        helper = "!f() { echo \"== $1\" >> '\(log.path)'; cat >> '\(log.path)'; }; f"
    }

    func vault(_ folder: URL) -> VaultGit {
        var v = VaultGit(folder: folder)
        v.environment = env
        v.helper = helper
        return v
    }

    @discardableResult
    func git(_ args: [String], in dir: URL) throws -> String {
        let p = Process()
        p.executableURL = URL(fileURLWithPath: "/usr/bin/git")
        p.arguments = ["-C", dir.path] + args
        p.environment = ProcessInfo.processInfo.environment.merging(env) { $1 }
        let out = Pipe()
        p.standardOutput = out
        p.standardError = out
        try p.run()
        let text = String(decoding: out.fileHandleForReading.readDataToEndOfFile(), as: UTF8.self)
        p.waitUntilExit()
        guard p.terminationStatus == 0 else { throw GitFailed(args: args, output: text) }
        return text.trimmingCharacters(in: .whitespacesAndNewlines)
    }

    struct GitFailed: Error {
        let args: [String]
        let output: String
    }

    func helperLog() -> String { (try? String(contentsOf: log, encoding: .utf8)) ?? "" }

    func write(_ text: String, _ path: String, in dir: URL) throws {
        let file = dir.appendingPathComponent(path)
        try FileManager.default.createDirectory(at: file.deletingLastPathComponent(), withIntermediateDirectories: true)
        try text.write(to: file, atomically: true, encoding: .utf8)
    }

    /// A bare repo whose main already has a README and a note.
    func remoteWithHistory() throws -> URL {
        let remote = root.appendingPathComponent("remote.git")
        let work = root.appendingPathComponent("work")
        try FileManager.default.createDirectory(at: work, withIntermediateDirectories: true)
        try git(["init", "-q", "--bare", "-b", "main", remote.path], in: root)
        try git(["init", "-q", "-b", "main"], in: work)
        try write("# Notes\n", "README.md", in: work)
        try write("from the other Mac\n", "Meetings/a.md", in: work)
        try git(["add", "-A"], in: work)
        try git(["commit", "-q", "-m", "first"], in: work)
        try git(["push", "-q", remote.path, "main"], in: work)
        return remote
    }

    @Test func aParentRepoIsNeverUsed() async throws {
        let parent = root.appendingPathComponent("home")
        try git(["init", "-q"], in: parent)
        try git(["remote", "add", "origin", "git@git.example.com:me/dotfiles.git"], in: parent)
        let notes = parent.appendingPathComponent("Ollo/notes")
        try FileManager.default.createDirectory(at: notes, withIntermediateDirectories: true)
        let v = vault(notes)

        #expect(await v.remote() == nil)
        _ = await v.disconnect()
        #expect(try git(["remote", "get-url", "origin"], in: parent) == "git@git.example.com:me/dotfiles.git")
    }

    @Test func checkUsesTheRepoOwnSSHCommand() async throws {
        let notes = root.appendingPathComponent("Ollo/notes")
        try FileManager.default.createDirectory(at: notes, withIntermediateDirectories: true)
        try git(["init", "-q", "-b", "main"], in: notes)
        let said = root.appendingPathComponent("ssh.log")
        let ssh = root.appendingPathComponent("my-ssh")
        try "#!/bin/sh\necho \"$@\" > '\(said.path)'\nexit 1\n".write(to: ssh, atomically: true, encoding: .utf8)
        try FileManager.default.setAttributes([.posixPermissions: 0o755], ofItemAtPath: ssh.path)
        try git(["config", "core.sshCommand", ssh.path], in: notes)
        try git(["remote", "add", "origin", "ssh://git@git.example.com/me/notes.git"], in: notes)

        _ = await vault(notes).check()

        let args = (try? String(contentsOf: said, encoding: .utf8)) ?? ""
        #expect(args.contains("-o StrictHostKeyChecking=accept-new"))
        #expect(args.contains("git.example.com"))
    }

    @Test func httpsTokenIsSavedAfterTheRepoIsMade() async throws {
        let notes = root.appendingPathComponent("Ollo/notes")
        let v = vault(notes)

        let result = await v.connect("https://127.0.0.1:1/you/notes.git", user: "me", token: "tok123")

        #expect(!result.output.contains("not in a git directory"))
        #expect(FileManager.default.fileExists(atPath: notes.appendingPathComponent(".git").path))
        #expect(try git(["config", "--local", "credential.useHttpPath"], in: notes) == "true")
        let said = helperLog()
        #expect(said.contains("== store"))
        #expect(said.contains("path=you/notes.git"))
        #expect(said.contains("password=tok123"))
    }

    @Test func disconnectForgetsATokenTheAppSaved() async throws {
        let notes = root.appendingPathComponent("notes")
        let v = vault(notes)
        _ = await v.connect("https://127.0.0.1:1/you/notes.git", user: "me", token: "tok123")

        _ = await v.disconnect()

        let said = helperLog()
        #expect(said.contains("== erase"))
        #expect(said.components(separatedBy: "== erase").last?.contains("path=you/notes.git") == true)
    }

    @Test func aCredentialTheAppDidntSaveIsLeftAlone() async throws {
        // A vault set up by hand, with a helper in the global config (as osxkeychain is in Apple's git).
        try "[credential]\n\thelper = \(helper)\n".write(to: root.appendingPathComponent("gitconfig"), atomically: false, encoding: .utf8)
        let notes = root.appendingPathComponent("notes")
        try FileManager.default.createDirectory(at: notes, withIntermediateDirectories: true)
        try git(["init", "-q", "-b", "main"], in: notes)
        try git(["remote", "add", "origin", "https://127.0.0.1:1/you/notes.git"], in: notes)
        let v = vault(notes)

        #expect(await v.forgetToken("https://127.0.0.1:1/you/notes.git") == false)
        _ = await v.disconnect()

        #expect(!helperLog().contains("== erase"))
    }

    @Test func firstConnectTakesTheRepoHistoryAndKeepsLocalNotes() async throws {
        let remote = try remoteWithHistory()
        let notes = root.appendingPathComponent("notes")
        try write("from this Mac\n", "Meetings/b.md", in: notes)
        let v = vault(notes)

        let result = await v.connect(remote.path)

        #expect(result.ok, "\(result.output)")
        #expect(FileManager.default.fileExists(atPath: notes.appendingPathComponent("README.md").path))
        #expect(FileManager.default.fileExists(atPath: notes.appendingPathComponent("Meetings/a.md").path))
        #expect(try String(contentsOf: notes.appendingPathComponent("Meetings/b.md"), encoding: .utf8) == "from this Mac\n")
        #expect(try git(["rev-parse", "HEAD"], in: notes) == git(["rev-parse", "main"], in: remote))
        #expect(try git(["rev-parse", "--abbrev-ref", "main@{upstream}"], in: notes) == "origin/main")
    }

    @Test func firstConnectLeavesClashingFilesForTheSync() async throws {
        let remote = try remoteWithHistory()
        let notes = root.appendingPathComponent("notes")
        try write("mine\n", "README.md", in: notes)
        let v = vault(notes)

        let result = await v.connect(remote.path)

        #expect(result.ok, "\(result.output)")
        #expect(try String(contentsOf: notes.appendingPathComponent("README.md"), encoding: .utf8) == "mine\n")
        #expect((try? git(["rev-parse", "--verify", "HEAD"], in: notes)) == nil)
    }
}

/// Connecting a repo says plainly what goes there and what stays there.
@Suite struct ConnectRepoTextTests {
    @Test func itSaysEachNoteHoldsTheWholeTranscript() {
        let text = VaultGit.connectText
        #expect(text.contains("full transcript"))
        #expect(text.contains("Anyone with access to the repo can read every transcript"))
        #expect(text.contains("discarded meeting"))
        #expect(text.contains("history"))
    }
}
