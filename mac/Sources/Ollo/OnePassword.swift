import Foundation

/// Reads a secret with the 1Password CLI, `op read`, and nothing else: no Keychain, no SDK, nothing written to disk.
/// The value lives in memory only, for as long as the caller keeps it.
enum OnePassword {
    struct Failure: LocalizedError {
        let message: String
        var errorDescription: String? { message }
    }

    /// Where `op` is. An app opened from Finder doesn't get the shell's PATH, so the usual install places are tried.
    static func executable() throws -> URL {
        let candidates = [Config.opPath, "/opt/homebrew/bin/op", "/usr/local/bin/op", "/usr/bin/op"].compactMap { $0 }
        for path in candidates where FileManager.default.isExecutableFile(atPath: path) {
            return URL(fileURLWithPath: path)
        }
        throw Failure(message: "The 1Password CLI (op) isn't installed. Install it, then turn on 1Password → Settings → Developer → \"Integrate with 1Password CLI\".")
    }

    /// `op read --no-newline <reference>`. 1Password may ask for Touch ID, so this can take a while; it runs off the
    /// main thread. The reference (op://vault/item/field) is not a secret and is the only argument.
    static func read(_ reference: String) async throws -> String {
        let op = try executable()
        return try await Task.detached(priority: .userInitiated) {
            let process = Process()
            process.executableURL = op
            process.arguments = ["read", "--no-newline", reference]
            let out = Pipe()
            let err = Pipe()
            process.standardOutput = out
            process.standardError = err
            process.standardInput = FileHandle.nullDevice
            try process.run()
            let value = out.fileHandleForReading.readDataToEndOfFile()
            let problem = err.fileHandleForReading.readDataToEndOfFile()
            process.waitUntilExit()
            guard process.terminationStatus == 0, let text = String(data: value, encoding: .utf8), !text.isEmpty else {
                let said = String(data: problem, encoding: .utf8)?.trimmingCharacters(in: .whitespacesAndNewlines) ?? ""
                throw Failure(message: "1Password couldn't read \(reference)." + (said.isEmpty ? "" : "\n\n\(said)"))
            }
            return text.trimmingCharacters(in: .whitespacesAndNewlines)
        }.value
    }
}
