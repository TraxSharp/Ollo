import AppKit
import Security

/// Where Ollo's two keys come from: the user key (opens Ollo) and the sync key (the sync job's uploads and
/// notes). Chosen in Settings → General, one source at a time: a failed read says so, and never falls back to another
/// source. With 1Password chosen, only `op read` is used; nothing else is touched.
enum KeySource: String, CaseIterable {
    /// New random keys each time Ollo starts, held in memory only ("This Mac" only: nobody types them).
    case fresh
    /// The macOS Keychain, this app's own items.
    case keychain
    /// 1Password's command-line tool (`op read`), at the item references in Settings.
    case onePassword
    /// Asked for when Ollo opens, held in memory only (a server).
    case ask

    var name: String {
        switch self {
        case .fresh: "Nowhere: new keys each time Ollo starts"
        case .keychain: "This Mac's Keychain"
        case .onePassword: "1Password"
        case .ask: "Nowhere: ask each time Ollo opens"
        }
    }

    /// Where a key comes from, in a startup step ("Your key, from the Keychain").
    var from: String {
        switch self {
        case .fresh: "made for this session"
        case .keychain: "from the Keychain"
        case .onePassword: "from 1Password"
        case .ask: "from you"
        }
    }

    /// The sources that fit a mode: fresh keys only on this Mac (a server's keys come from its setup), asking only
    /// for a server (on this Mac, nobody knows keys to type).
    static func choices(for mode: Mode) -> [KeySource] {
        mode == .local ? [.fresh, .keychain, .onePassword] : [.keychain, .onePassword, .ask]
    }

    /// For someone who hasn't chosen: no stored keys on this Mac, the Keychain for a server.
    static func standard(for mode: Mode) -> KeySource { mode == .local ? .fresh : .keychain }
}

enum KeyName: String {
    case user, sync

    var label: String { self == .user ? "user key" : "sync key" }
}

@MainActor
enum Keys {
    struct Failure: LocalizedError {
        let message: String
        /// The person cancelled (asked for a key, or the Keychain's prompt).
        var cancelled = false
        var errorDescription: String? { message }
    }

    /// Keys made or typed this session, in memory only.
    private static var session: [KeyName: String] = [:]

    /// The source in use for the current mode: the one chosen, if it fits the mode, else the standard one.
    static var source: KeySource {
        let mode = Config.mode ?? .local
        if let chosen = Config.keySource, KeySource.choices(for: mode).contains(chosen) { return chosen }
        return KeySource.standard(for: mode)
    }

    /// A key from the chosen source. `asking`: whether a key that isn't there yet may be asked for (the sync job's
    /// runs never ask: they wait until Ollo has the keys).
    static func read(_ key: KeyName, asking: Bool = true) async throws -> String {
        switch source {
        case .onePassword:
            guard let ref = key == .user ? Config.userKeyRef : Config.syncKeyRef else {
                throw Failure(message: "Ollo keeps its keys in 1Password, but no item is set for its \(key.label) yet. Choose them in Settings → General.")
            }
            return try await OnePassword.read(ref)
        case .fresh:
            if let k = session[key] { return k }
            let k = try random()
            session[key] = k
            return k
        case .keychain:
            // Only a key that isn't there is made or asked for: a Keychain that is locked, or that wasn't allowed to
            // answer, is an error, never a reason to replace the key.
            if let k = try Keychain.read(key) { return k }
            // On this Mac any random key does, so it's made and kept; a server's comes from its setup.
            if Config.mode != .remote {
                let k = try random()
                try Keychain.save(key, k)
                return k
            }
            guard asking else { throw Failure(message: "The Keychain has no Ollo \(key.label) yet.") }
            try ask(save: true)
            guard let k = try Keychain.read(key) else { throw Failure(message: "The Keychain has no Ollo \(key.label).") }
            return k
        case .ask:
            if let k = session[key] { return k }
            guard asking else { throw Failure(message: "No \(key.label) was given yet.", cancelled: true) }
            try ask(save: false)
            guard let k = session[key] else { throw Failure(message: "No \(key.label) was given.", cancelled: true) }
            return k
        }
    }

    /// Forgets keys held in memory (a new source, or new keys typed).
    static func forget() { session = [:] }

    /// Asks for a server's two keys (its setup printed them), and keeps them in the Keychain or in memory.
    static func ask(save: Bool) throws {
        let user = NSSecureTextField()
        let sync = NSSecureTextField()
        for f in [user, sync] { f.widthAnchor.constraint(equalToConstant: 320).isActive = true }
        user.placeholderString = "User key (40 letters and digits)"
        sync.placeholderString = "Sync key"
        let box = NSStackView(views: [user, sync])
        box.orientation = .vertical
        box.spacing = 8
        box.frame = NSRect(x: 0, y: 0, width: 320, height: 56)
        let alert = NSAlert()
        alert.messageText = "Your server's keys"
        alert.informativeText = save
            ? "Whoever set up your Ollo server has them: its setup printed both. They're kept in this Mac's Keychain."
            : "Whoever set up your Ollo server has them: its setup printed both. They're kept only until Ollo quits."
        alert.accessoryView = box
        alert.addButton(withTitle: save ? "Save" : "Open Ollo")
        alert.addButton(withTitle: "Cancel")
        alert.window.initialFirstResponder = user
        NSApp.activate()
        guard alert.runModal() == .alertFirstButtonReturn else { throw Failure(message: "Ollo needs your server's keys to open it.", cancelled: true) }
        let u = user.stringValue.trimmingCharacters(in: .whitespacesAndNewlines)
        let s = sync.stringValue.trimmingCharacters(in: .whitespacesAndNewlines)
        guard Keys.looksRight(u), Keys.looksRight(s) else {
            throw Failure(message: "Those don't look like Ollo keys: each is 32 or more letters and digits.")
        }
        if save {
            try Keychain.save(.user, u)
            try Keychain.save(.sync, s)
        } else {
            session[.user] = u
            session[.sync] = s
        }
    }

    static func looksRight(_ key: String) -> Bool {
        key.count >= 32 && key.allSatisfy { $0.isASCII && ($0.isLetter || $0.isNumber) }
    }

    /// 40 random letters and digits, each as likely as the others: bytes from 248 up are thrown away, since 248 is
    /// the largest multiple of 62 a byte holds. If this Mac can't give random bytes, no key is made.
    static func random(using fill: (inout [UInt8]) -> OSStatus = { SecRandomCopyBytes(kSecRandomDefault, $0.count, &$0) }) throws -> String {
        let alphabet = Array("ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789")
        var key: [Character] = []
        while key.count < 40 {
            var bytes = [UInt8](repeating: 0, count: 64)
            let status = fill(&bytes)
            guard status == errSecSuccess else { throw Failure(message: "This Mac couldn't make a random key (error \(status)).") }
            for byte in bytes where byte < 248 && key.count < 40 { key.append(alphabet[Int(byte) % alphabet.count]) }
        }
        return String(key)
    }
}

/// Ollo's two keys in the login Keychain: generic passwords of service "Ollo", one per key.
enum Keychain {
    private static let service = "Ollo"

    private static func query(_ key: KeyName) -> [String: Any] {
        [kSecClass as String: kSecClassGenericPassword, kSecAttrService as String: service, kSecAttrAccount as String: key.label]
    }

    /// The key, or nil if the Keychain has none. A Keychain that is locked or wasn't allowed to answer throws.
    static func read(_ key: KeyName) throws -> String? {
        var q = query(key)
        q[kSecReturnData as String] = true
        q[kSecMatchLimit as String] = kSecMatchLimitOne
        var out: AnyObject?
        let status = SecItemCopyMatching(q as CFDictionary, &out)
        return try value(status: status, data: out as? Data, key: key)
    }

    /// What the Keychain's answer means: only errSecItemNotFound is a key that isn't there.
    static func value(status: OSStatus, data: Data?, key: KeyName) throws -> String? {
        switch status {
        case errSecSuccess:
            return data.flatMap { String(data: $0, encoding: .utf8) }
        case errSecItemNotFound:
            return nil
        case errSecUserCanceled, errSecAuthFailed:
            throw Keys.Failure(message: "macOS asked whether Ollo may use its \(key.label) in the Keychain, and it wasn't allowed. Try again, and choose Allow.")
        default:
            throw Keys.Failure(message: "The Keychain didn't give Ollo its \(key.label) (error \(status)). If it is locked, unlock it, then try again.")
        }
    }

    static func save(_ key: KeyName, _ value: String) throws {
        SecItemDelete(query(key) as CFDictionary)
        var q = query(key)
        q[kSecValueData as String] = Data(value.utf8)
        q[kSecAttrLabel as String] = "Ollo \(key.label)"
        q[kSecAttrAccessible as String] = kSecAttrAccessibleAfterFirstUnlockThisDeviceOnly
        let status = SecItemAdd(q as CFDictionary, nil)
        guard status == errSecSuccess else {
            throw Keys.Failure(message: "The Keychain didn't keep the \(key.label) (error \(status)).")
        }
    }

    static func delete() {
        for key in [KeyName.user, .sync] { SecItemDelete(query(key) as CFDictionary) }
    }

    static var has: Bool { (try? read(.user)) != nil }
}
