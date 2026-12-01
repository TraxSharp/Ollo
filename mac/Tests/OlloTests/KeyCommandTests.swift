import Foundation
import Testing
@testable import Ollo

/// Reading a key with a command the person set (a password manager's CLI). Only /bin/sh and its built-ins run here:
/// never a real password manager.
@Suite struct KeyCommandTests {
    static let key = "Abcdefghij0123456789Abcdefghij0123456789"

    @Test func theFirstLineTrimmedIsTheKey() async throws {
        #expect(try await KeyCommand.run("printf '  \(Self.key)  \\nsomething else\\n'") == Self.key)
        #expect(try await KeyCommand.run("printf '\(Self.key)'") == Self.key)
    }

    @Test func aFailingCommandSaysWhatItPrintedOnStderrButNeverStdout() async {
        let error = await failure("echo \(Self.key); echo 'vault is locked' >&2; exit 3")
        #expect(error?.message.contains("3") == true)
        #expect(error?.said == "vault is locked")
        #expect(error.map(describe)?.contains(Self.key) == false)
    }

    @Test func emptyOutputIsAnError() async {
        let error = await failure("true")
        #expect(error?.message.contains("nothing") == true)
    }

    @Test func aFirstLineThatIsntAKeyIsAnErrorThatDoesntShowIt() async {
        let secret = "not-a-key-but-maybe-a-secret"
        let error = await failure("echo \(secret)")
        #expect(error != nil)
        #expect(error.map(describe)?.contains(secret) == false)
    }

    @Test func aCommandThatTakesTooLongIsStopped() async {
        let started = Date()
        let error = await failure("echo waiting >&2; sleep 20", timeout: 0.5)
        #expect(error?.timedOut == true)
        #expect(Date().timeIntervalSince(started) < 10)
    }

    @Test func aChildThatKeepsTheOutputOpenDoesntHoldUpTheKey() async throws {
        let started = Date()
        #expect(try await KeyCommand.run("echo \(Self.key); (sleep 20 &)", timeout: 15) == Self.key)
        #expect(Date().timeIntervalSince(started) < 10)
    }

    @Test func getsNoStdin() async {
        // `read` from /dev/null gets nothing and fails at once, rather than waiting for input.
        let error = await failure("read x && echo \"$x\"", timeout: 5)
        #expect(error?.timedOut == false)
    }

    @Test func homebrewIsOnThePath() async throws {
        #expect(KeyCommand.path("/usr/bin:/bin") == "/usr/bin:/bin:/opt/homebrew/bin:/usr/local/bin")
        #expect(KeyCommand.path("/usr/local/bin:/usr/bin") == "/usr/local/bin:/usr/bin:/opt/homebrew/bin")
        #expect(KeyCommand.path(nil) == "/usr/bin:/bin:/usr/sbin:/sbin:/opt/homebrew/bin:/usr/local/bin")
        let path = try await KeyCommand.run("case \"$PATH\" in *:/opt/homebrew/bin:/usr/local/bin) echo \(Self.key);; *) echo no;; esac",
                                            environment: ["PATH": "/usr/bin:/bin"])
        #expect(path == Self.key)
    }

    @Test func stderrKeepsItsLastLines() {
        let text = (1...30).map { "line \($0)" }.joined(separator: "\n") + "\n"
        let tail = KeyCommand.tail(text)
        #expect(tail.hasPrefix("line 11\n"))
        #expect(tail.hasSuffix("line 30"))
        #expect(KeyCommand.tail("") == "")
    }

    @Test func eachPasswordManagerHasAnExample() {
        let user = KeyCommand.examples(.user).map(\.command)
        #expect(user.contains("op read \"op://<vault>/Ollo user key/password\""))
        #expect(user.contains("bw get password \"Ollo user key\""))
        #expect(user.contains("pass show ollo/user-key"))
        #expect(user.contains { $0.hasPrefix("security find-generic-password -s") && $0.hasSuffix(" -w") })
        #expect(KeyCommand.examples(.sync).map(\.command).contains("pass show ollo/sync-key"))
    }

    private func failure(_ command: String, timeout: TimeInterval = 60) async -> KeyCommand.Failure? {
        do {
            _ = try await KeyCommand.run(command, timeout: timeout)
            return nil
        } catch {
            return error as? KeyCommand.Failure
        }
    }

    private func describe(_ f: KeyCommand.Failure) -> String { "\(f.message) \(f.said) \(f.localizedDescription)" }
}
