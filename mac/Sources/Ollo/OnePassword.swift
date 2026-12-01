import Foundation

/// Reads a secret with the 1Password CLI, `op read`, and nothing else: no Keychain, no SDK, nothing written to disk.
/// The value lives in memory only, for as long as the caller keeps it.
enum OnePassword {
    struct Failure: LocalizedError {
        enum Kind { case notInstalled, missingItem, other }
        var kind: Kind = .other
        let message: String
        /// What op itself said, for the troubleshooting details.
        var said: String = ""
        var errorDescription: String? { message }
    }

    /// Where `op` is. An app opened from Finder doesn't get the shell's PATH, so the usual install places are tried.
    static func executable() throws -> URL {
        let candidates = [Config.opPath, "/opt/homebrew/bin/op", "/usr/local/bin/op", "/usr/bin/op"].compactMap { $0 }
        for path in candidates where FileManager.default.isExecutableFile(atPath: path) {
            return URL(fileURLWithPath: path)
        }
        throw Failure(kind: .notInstalled, message: "Ollo keeps its keys in 1Password, and reads them with 1Password's command-line tool, which isn't installed yet. Install it, then in the 1Password app turn on Settings → Developer → “Integrate with 1Password CLI”.")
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
                let lower = said.lowercased()
                if lower.contains("isn't an item") || lower.contains("not find item") || lower.contains("no item")
                    || lower.contains("isn't a vault") || lower.contains("isn't a field") {
                    throw Failure(kind: .missingItem, message: "1Password has no “\(itemName(reference))” yet.", said: said)
                }
                if lower.contains("not currently signed in") || lower.contains("authorization") || lower.contains("dismissed") || lower.contains("timeout") || lower.contains("timed out") {
                    throw Failure(message: "1Password didn't let Ollo read its keys. Unlock 1Password and approve Ollo when it asks, then try again.", said: said)
                }
                throw Failure(message: "1Password couldn't read “\(itemName(reference))”.", said: said)
            }
            return text.trimmingCharacters(in: .whitespacesAndNewlines)
        }.value
    }

    /// Whether `text` is a 1Password secret reference: op://vault/item/field (a section may come before the field),
    /// with nothing that could pass as one of op's options.
    static func isReference(_ text: String) -> Bool {
        guard text.hasPrefix("op://"), !text.contains(" -"), !text.contains("\n") else { return false }
        let parts = text.dropFirst("op://".count).split(separator: "/", omittingEmptySubsequences: false)
        return (3...4).contains(parts.count) && parts.allSatisfy { !$0.isEmpty }
    }

    /// "Ollo user key", from op://Vault/Ollo user key/password.
    static func itemName(_ reference: String) -> String {
        let parts = reference.replacingOccurrences(of: "op://", with: "").split(separator: "/")
        return parts.count >= 2 ? String(parts[1]) : reference
    }

    /// Makes a new password item for a reference (op://vault/item/password) with a fresh random key, using
    /// `op item create`. 1Password makes the key; it is never printed, passed in, or seen by the app here: the app
    /// reads it afterwards with `op read`, like any other time.
    static func create(_ reference: String) async throws {
        let parts = reference.replacingOccurrences(of: "op://", with: "").split(separator: "/").map(String.init)
        guard parts.count == 3, parts[2] == "password" else {
            throw Failure(message: "Ollo can only create a key at op://<vault>/<item>/password, not \(reference).")
        }
        let op = try executable()
        try await Task.detached(priority: .userInitiated) {
            let process = Process()
            process.executableURL = op
            process.arguments = ["item", "create", "--category=password", "--vault=\(parts[0])", "--title=\(parts[1])",
                                 "--generate-password=letters,digits,40", "--tags=ollo"]
            let err = Pipe()
            process.standardOutput = FileHandle.nullDevice // op prints the item, password included: not kept
            process.standardError = err
            process.standardInput = FileHandle.nullDevice
            try process.run()
            let problem = err.fileHandleForReading.readDataToEndOfFile()
            process.waitUntilExit()
            guard process.terminationStatus == 0 else {
                let said = String(decoding: problem, as: UTF8.self).trimmingCharacters(in: .whitespacesAndNewlines)
                throw Failure(message: "1Password couldn't create “\(parts[1])”.", said: said)
            }
        }.value
    }
}
