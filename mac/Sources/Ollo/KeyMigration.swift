import Foundation

/// Settings from before keys came from one of three sources (nothing, the Keychain, a command), moved over once and
/// quietly: keys in 1Password become the commands that read them (`op read`), and the two "nowhere" choices become
/// nothing. A new install (no mode chosen yet) only gets the marker. What changed goes in a log line; the keys
/// themselves are never read here.
enum KeyMigration {
    /// Moves `defaults` over, and says what it did; nil when there was nothing to do. `syncJobRef` is the 1Password
    /// item the sync job's LaunchAgent was set up with, used by someone who never set the items in Settings.
    static func run(_ defaults: UserDefaults, syncJobRef: String?) -> String? {
        guard defaults.integer(forKey: "KeySettingsVersion") < 1 else { return nil }
        defaults.set(1, forKey: "KeySettingsVersion")
        let raw = defaults.string(forKey: "KeySource")
        let stored = (defaults.string(forKey: "UserKeyRef"), defaults.string(forKey: "SyncKeyRef"))
        let userRef = ref(.user, stored: stored.0, syncJobRef: syncJobRef)
        let syncRef = ref(.sync, stored: stored.1, syncJobRef: syncJobRef)
        // Before there was a choice, keys were in 1Password once a mode was set and items were known.
        let onePassword = raw == "onePassword" || (raw == nil && defaults.string(forKey: "Mode") != nil && userRef != nil)
        var line: String?
        if onePassword {
            let op = defaults.string(forKey: "OpPath").flatMap { $0.isEmpty || $0 == "/opt/homebrew/bin/op" || $0 == "/usr/local/bin/op" ? nil : quote($0) } ?? "op"
            for (key, ref) in [("UserKeyCommand", userRef), ("SyncKeyCommand", syncRef)] {
                if let ref { defaults.set("\(op) read --no-newline \(quote(ref))", forKey: key) }
            }
            defaults.set(KeySource.command.rawValue, forKey: "KeySource")
            line = "Keys: 1Password became the command source, with `op read` commands for its items."
        } else if raw == "fresh" || raw == "ask" || (raw == nil && defaults.string(forKey: "Mode") == Mode.local.rawValue) {
            // Unchosen on this Mac meant fresh keys each launch: it stays that way, and only a new install gets the Keychain.
            defaults.set(KeySource.nothing.rawValue, forKey: "KeySource")
            line = "Keys: “\(raw ?? "fresh")” became “nothing” (no keys stored)."
        }
        let leftovers = ["UserKeyRef", "SyncKeyRef", "OpPath"].filter { defaults.object(forKey: $0) != nil }
        leftovers.forEach(defaults.removeObject(forKey:))
        if line == nil && !leftovers.isEmpty { line = "Keys: removed the unused \(leftovers.joined(separator: ", "))." }
        return line
    }

    /// A key's 1Password item: the one set in Settings, else the sync job's (its user key is the item named alike).
    static func ref(_ key: KeyName, stored: String?, syncJobRef: String?) -> String? {
        if let stored, !stored.isEmpty { return stored }
        guard let syncJobRef, !syncJobRef.isEmpty else { return nil }
        return key == .sync ? syncJobRef : syncJobRef.replacingOccurrences(of: "Ollo sync key", with: "Ollo user key")
    }

    /// `text` in double quotes for /bin/sh, with the characters that are special there escaped.
    static func quote(_ text: String) -> String {
        var out = "\""
        for c in text {
            if "\"$`\\".contains(c) { out.append("\\") }
            out.append(c)
        }
        return out + "\""
    }
}
