import Foundation

/// Reads a key with a command the person set in Settings, such as their password manager's CLI: `/bin/sh -c
/// <command>`, with no stdin and Homebrew's folders on the PATH (an app opened from Finder doesn't get the shell's).
/// The first line it prints, trimmed, is the key. What it prints is never logged or shown: an error carries only the
/// end of its stderr.
enum KeyCommand {
    struct Failure: LocalizedError {
        let message: String
        /// The last lines the command wrote to stderr, for the details.
        var said = ""
        var timedOut = false
        var errorDescription: String? { message }
    }

    /// A password manager may show an unlock prompt first, so it gets a minute.
    static let defaultTimeout: TimeInterval = 60

    /// Runs `command` and returns the key it printed, checked with `accepts` (Keys.looksRight unless another kind of
    /// secret is read, such as a GitHub token); `expected` names what it should have printed.
    static func run(_ command: String, timeout: TimeInterval = defaultTimeout,
                    environment: [String: String] = ProcessInfo.processInfo.environment,
                    accepts: (String) -> Bool = Keys.looksRight,
                    expected: String = "a Ollo key (32 or more letters and digits)") async throws -> String {
        var env = environment
        env["PATH"] = path(environment["PATH"])
        let result = try await KeyCommandRun(command: command, environment: env).finish(timeout: timeout)
        let said = tail(String(decoding: result.err, as: UTF8.self))
        if result.timedOut {
            throw Failure(message: "The command didn't finish within \(Int(timeout)) seconds, so it was stopped.", said: said, timedOut: true)
        }
        guard result.status == 0 else {
            throw Failure(message: "The command failed (it exited \(result.status)).", said: said)
        }
        guard let key = firstLine(result.out) else {
            throw Failure(message: "The command printed nothing.", said: said)
        }
        guard accepts(key) else {
            throw Failure(message: "The first line the command printed isn't \(expected).", said: said)
        }
        return key
    }

    /// The PATH a command runs with: the one given (or the system's), with /opt/homebrew/bin and /usr/local/bin added
    /// at the end when missing.
    static func path(_ existing: String?) -> String {
        var parts = (existing?.isEmpty == false ? existing! : "/usr/bin:/bin:/usr/sbin:/sbin").split(separator: ":").map(String.init)
        for extra in ["/opt/homebrew/bin", "/usr/local/bin"] where !parts.contains(extra) { parts.append(extra) }
        return parts.joined(separator: ":")
    }

    /// The first line of what a command printed, trimmed; nil when that is empty.
    static func firstLine(_ data: Data) -> String? {
        let text = String(decoding: data, as: UTF8.self)
        let line = text.split(separator: "\n", maxSplits: 1, omittingEmptySubsequences: false).first.map(String.init) ?? ""
        let key = line.trimmingCharacters(in: .whitespacesAndNewlines)
        return key.isEmpty ? nil : key
    }

    /// The last `lines` lines of `text`, trimmed.
    static func tail(_ text: String, lines: Int = 20) -> String {
        let all = text.trimmingCharacters(in: .whitespacesAndNewlines).split(separator: "\n", omittingEmptySubsequences: false)
        return all.suffix(lines).joined(separator: "\n")
    }

    /// Example commands for a key, one per password manager, for Settings and the sheet that shows fresh keys.
    static func examples(_ key: KeyName) -> [(manager: String, command: String)] {
        let item = key == .user ? "Ollo user key" : "Ollo sync key"
        let slug = key == .user ? "user-key" : "sync-key"
        return [
            ("1Password", "op read \"op://<vault>/\(item)/password\""),
            ("Bitwarden", "bw get password \"\(item)\""),
            ("pass", "pass show ollo/\(slug)"),
            ("macOS Keychain", "security find-generic-password -s \"\(item)\" -w"),
        ]
    }
}
