import Foundation
import Security

/// The opt-in cloud model (Settings → AI Models), off by default: a provider that writes the summaries, checks, Ask
/// answers and live agenda of meetings outside Keep-local projects, instead of the AI app on this Mac. Speech recognition never
/// uses it. Its key is kept where the other keys are (Keys: nowhere, the Keychain, or a command) and handed to the
/// server on its stdin; the rest is in the app's defaults:
///   defaults write net.traxsharp.ollo CloudProvider anthropic|openai|custom
///   defaults write net.traxsharp.ollo CloudURL https://llm.example.com/v1          (custom only)
///   defaults write net.traxsharp.ollo CloudModel / CloudDecisionModel / CloudEmbeddingModel   (optional: the defaults)
///   defaults write net.traxsharp.ollo CloudKeyCommand 'op read op://Private/Anthropic/key'   (the command source only)
///   CloudConsent: the day you agreed to the warning in Settings. Without it the cloud model stays off.
enum CloudProvider: String, CaseIterable, Sendable {
    case anthropic, openai, custom

    var name: String {
        switch self {
        case .anthropic: "Anthropic (Claude)"
        case .openai: "OpenAI"
        case .custom: "Another (OpenAI-compatible)"
        }
    }

    /// What the page calls it in "Summaries: Claude (cloud)".
    var short: String {
        switch self {
        case .anthropic: "Claude"
        case .openai: "OpenAI"
        case .custom: "a custom API"
        }
    }

    /// The fixed address of a preset; nil for custom (you enter it).
    var base: String? {
        switch self {
        case .anthropic: "https://api.anthropic.com/v1"
        case .openai: "https://api.openai.com/v1"
        case .custom: nil
        }
    }

    /// The default models: for summaries and Ask; for the checks and the live agenda (asked every 20 s, so cheaper);
    /// for search by meaning (Anthropic has none).
    var model: String? {
        switch self {
        case .anthropic: "claude-opus-5-5"
        case .openai: "gpt-6.2-sol"
        case .custom: nil
        }
    }

    var decisionModel: String? {
        switch self {
        case .anthropic: "claude-haiku-5-5"
        case .openai: "gpt-6-luna"
        case .custom: nil
        }
    }

    var embeddingModel: String? {
        switch self {
        case .openai: "text-embedding-3-small"
        case .anthropic, .custom: nil
        }
    }
}

enum CloudSettings {
    private static var defaults: UserDefaults { .standard }

    private static func text(_ key: String) -> String? {
        defaults.string(forKey: key).map { $0.trimmingCharacters(in: .whitespacesAndNewlines) }.flatMap { $0.isEmpty ? nil : $0 }
    }

    /// The provider chosen, or nil: no cloud model.
    static var provider: CloudProvider? {
        get { text("CloudProvider").flatMap(CloudProvider.init(rawValue:)) }
        set { defaults.set(newValue?.rawValue, forKey: "CloudProvider") }
    }

    static var url: String? {
        get { text("CloudURL") }
        set { defaults.set(newValue, forKey: "CloudURL") }
    }

    static var model: String? {
        get { text("CloudModel") }
        set { defaults.set(newValue, forKey: "CloudModel") }
    }

    static var decisionModel: String? {
        get { text("CloudDecisionModel") }
        set { defaults.set(newValue, forKey: "CloudDecisionModel") }
    }

    static var embeddingModel: String? {
        get { text("CloudEmbeddingModel") }
        set { defaults.set(newValue, forKey: "CloudEmbeddingModel") }
    }

    /// The day the warning was agreed to (yyyy-MM-dd); nil: never, so the cloud model is off.
    static var consent: String? {
        get { text("CloudConsent") }
        set { defaults.set(newValue, forKey: "CloudConsent") }
    }

    /// The command that prints the cloud key (the command source only).
    static var keyCommand: String? {
        get { text("CloudKeyCommand") }
        set { defaults.set(newValue?.trimmingCharacters(in: .whitespacesAndNewlines), forKey: "CloudKeyCommand") }
    }

    /// Whether a command's first line can be a provider's API key (sk-ant-…, sk-proj-…, a custom API's token): not Ollo's
    /// own key format, which only the user and sync keys must have.
    nonisolated static func looksLikeKey(_ key: String) -> Bool {
        key.count >= 20 && key.allSatisfy { $0.isASCII && !$0.isWhitespace && !$0.isNewline && $0.asciiValue.map { $0 > 32 && $0 < 127 } == true }
    }

    /// A provider is chosen and agreed to (the key is read at start).
    static var isOn: Bool { provider != nil && consent != nil }

    /// Turns the cloud model off and forgets the agreement (and, separately, the key: CloudKey.forget).
    static func turnOff() {
        provider = nil
        consent = nil
    }

    /// The one host the server may then reach: a preset's, or the custom address's when it is plain https:// with a
    /// host name (no user, password, query or fragment). Nil: not usable.
    static func host(_ provider: CloudProvider, url: String?) -> String? {
        let text = provider.base ?? url?.trimmingCharacters(in: .whitespacesAndNewlines) ?? ""
        guard let parts = URLComponents(string: text), parts.scheme?.lowercased() == "https",
              let host = parts.host?.lowercased(), host.contains("."),
              parts.user == nil, parts.password == nil, parts.query == nil, parts.fragment == nil else { return nil }
        return host
    }

    /// The server's arguments for the cloud model as set (none when it is off). The key isn't one: it goes on stdin.
    static func arguments(provider: CloudProvider?, url: String?, model: String?, decisionModel: String?, embeddingModel: String?, consent: String?) -> [String] {
        guard let provider, let consent else { return [] }
        var args = ["--Ollo:Cloud:Provider=\(provider.rawValue)", "--Ollo:Cloud:Consent=\(consent)"]
        if provider == .custom, let url { args.append("--Ollo:Cloud:Url=\(url)") }
        if let model { args.append("--Ollo:Cloud:Model=\(model)") }
        if let decisionModel { args.append("--Ollo:Cloud:DecisionModel=\(decisionModel)") }
        if let embeddingModel { args.append("--Ollo:Cloud:EmbeddingModel=\(embeddingModel)") }
        return args
    }

    static var arguments: [String] {
        arguments(provider: provider, url: url, model: model, decisionModel: decisionModel, embeddingModel: embeddingModel, consent: consent)
    }

    /// The warning shown once, before the cloud model is turned on: exactly what is sent, whose terms apply, and who
    /// should be told.
    static func warning(host: String) -> String {
        """
        For every meeting outside a project marked “Keep local”, Ollo then sends to \(host):
        • the full transcript, with the names you gave the speakers, your title, the date, your notes and your notes at moments in the meeting, the tags you use, your corrections' spellings and your projects' names, to write the summary;
        • the summary's points with the lines they cite, and the project's open action items and decisions from earlier meetings (its memory), to check and follow them up; for a meeting with no project, your projects' recent meeting titles and gists, to suggest where it belongs;
        • while you record: the newest lines of the live transcript every 20 seconds, with the project's memory, for the live agenda; the whole live transcript every 5 minutes, for its “so far”; and the stretch you ask Catch me up about;
        • your Ask questions, with the notes and passages of your meetings found for them;
        • with the provider's embedding model (OpenAI's) and none of your own: the text of your meetings, earlier ones too, and of what is searched for, to search by meaning.

        A Keep-local project's meetings, name and tags are never sent.

        Speech recognition stays on this Mac: the audio is never sent.

        The provider's terms decide how long it keeps what it is sent, and whether it trains on it. Read them first.

        The people on your calls should know that what they say goes to \(host).
        """
    }

    /// What Settings says about search by meaning with this provider.
    static func searchNote(_ provider: CloudProvider, localEmbedding: String?) -> String {
        if let localEmbedding { return "Search by meaning keeps using \(localEmbedding) on this Mac, for every meeting." }
        if provider.embeddingModel != nil { return "Search by meaning uses \(provider.short)'s embedding model for meetings outside Keep-local projects; Keep-local ones are found by their words." }
        return "\(provider.short) has no embedding model: search by meaning uses an embedding model on this Mac if you choose one above, else words only."
    }

    static func today(_ date: Date = Date()) -> String {
        let f = DateFormatter()
        f.locale = Locale(identifier: "en_US_POSIX")
        f.timeZone = TimeZone(identifier: "UTC")
        f.dateFormat = "yyyy-MM-dd"
        return f.string(from: date)
    }
}

/// The cloud provider's API key, from the source the other keys use (Keys.source). Never logged, never on a command
/// line: LocalServer writes it to the server's stdin.
@MainActor
enum CloudKey {
    /// Typed in Settings with the source "Nowhere": kept until Ollo quits.
    private static var session: String?

    /// The key, or nil when none is there (with a command source, the command's failure is an error).
    static func read() async throws -> String? {
        switch Keys.source {
        case .nothing: return session
        case .keychain: return try Keychain.readCloud()
        case .command:
            guard let command = CloudSettings.keyCommand else { return nil }
            return try await KeyCommand.run(command, accepts: CloudSettings.looksLikeKey,
                                            expected: "an API key (20 or more characters, no spaces)")
        }
    }

    /// Keeps a key typed in Settings: in the Keychain, or in memory (the command source reads its own).
    static func save(_ key: String) throws {
        switch Keys.source {
        case .nothing: session = key
        case .keychain: try Keychain.saveCloud(key)
        case .command: break
        }
    }

    static func forget() {
        session = nil
        Keychain.deleteCloud()
    }

    /// For the server's start: the key when the cloud model is on and the key is there; else nil, and the server runs
    /// with the local model only (the reason goes to the app's log).
    static func forServer() async -> String? {
        guard CloudSettings.isOn else { return nil }
        do {
            guard let key = try await read(), !key.isEmpty else {
                Paths.note("The cloud model is on but has no API key \(Keys.source == .nothing ? "this session" : Keys.source.from(.local)): Ollo uses only the AI app on this Mac until it has one (Settings → AI Models).")
                return nil
            }
            return key
        } catch {
            Paths.note("The cloud model's API key couldn't be read (\(error.localizedDescription)): Ollo uses only the AI app on this Mac.")
            return nil
        }
    }
}

extension Keychain {
    private static var cloudQuery: [String: Any] {
        [kSecClass as String: kSecClassGenericPassword, kSecAttrService as String: Flavor.name, kSecAttrAccount as String: "cloud API key"]
    }

    static func readCloud() throws -> String? {
        var q = cloudQuery
        q[kSecReturnData as String] = true
        q[kSecMatchLimit as String] = kSecMatchLimitOne
        var out: AnyObject?
        let status = SecItemCopyMatching(q as CFDictionary, &out)
        switch status {
        case errSecSuccess: return (out as? Data).flatMap { String(data: $0, encoding: .utf8) }
        case errSecItemNotFound: return nil
        default: throw Keys.Failure(message: "The Keychain didn't give Ollo the cloud model's API key (error \(status)).")
        }
    }

    static func saveCloud(_ value: String) throws {
        SecItemDelete(cloudQuery as CFDictionary)
        var q = cloudQuery
        q[kSecValueData as String] = Data(value.utf8)
        q[kSecAttrLabel as String] = "Ollo cloud API key"
        q[kSecAttrAccessible as String] = kSecAttrAccessibleAfterFirstUnlockThisDeviceOnly
        let status = SecItemAdd(q as CFDictionary, nil)
        guard status == errSecSuccess else { throw Keys.Failure(message: "The Keychain didn't keep the cloud model's API key (error \(status)).") }
    }

    static func deleteCloud() { SecItemDelete(cloudQuery as CFDictionary) }
}
