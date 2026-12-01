import AppKit

/// Where Ollo runs: on this Mac (the bundled server, LocalServer) or on a server over Tailscale.
enum Mode: String {
    case local, remote
}

/// The app's settings, in its defaults (net.traxsharp.ollo). None of them is a secret: the keys themselves are kept where
/// Settings says (Keys: made fresh, the Keychain, or 1Password), and these hold only which place and where in it.
///   defaults write net.traxsharp.ollo Mode local|remote
///   defaults write net.traxsharp.ollo ServerURL https://ollo.<tailnet>.ts.net
///   defaults write net.traxsharp.ollo UserKeyRef "op://<vault>/Ollo user key/password"   (1Password only)
///   defaults write net.traxsharp.ollo SyncKeyRef "op://<vault>/Ollo sync key/password"
///   defaults write net.traxsharp.ollo LocalPort 5410
///   defaults write net.traxsharp.ollo ModelURL http://localhost:1234/v1     (This Mac: the summaries' model server)
///   defaults write net.traxsharp.ollo Model qwen3.6-35b-a3b
///   defaults write net.traxsharp.ollo EmbeddingModel text-embedding-nomic-embed-text-v1.5   (optional)
///   defaults write net.traxsharp.ollo DecisionModel nimble-9b-v3                            (optional, llama-server)
///   defaults write net.traxsharp.ollo OpPath /opt/homebrew/bin/op
enum Config {
    private static var defaults: UserDefaults { .standard }

    static var opPath: String? { defaults.string(forKey: "OpPath") }

    static var mode: Mode? {
        get { defaults.string(forKey: "Mode").flatMap(Mode.init(rawValue:)) }
        set { defaults.set(newValue?.rawValue, forKey: "Mode") }
    }

    /// The remote server, as scheme://host[:port].
    static var serverURL: URL? {
        get { defaults.string(forKey: "ServerURL").flatMap(origin) }
        set { defaults.set(newValue?.absoluteString, forKey: "ServerURL") }
    }

    static var localPort: Int {
        get {
            let port = defaults.integer(forKey: "LocalPort")
            return (1024...65535).contains(port) ? port : 5410
        }
        set { defaults.set(newValue, forKey: "LocalPort") }
    }

    static var localURL: URL { URL(string: "http://127.0.0.1:\(localPort)")! }

    /// The page's server in the current mode.
    static var pageURL: URL? { mode == .local ? localURL : serverURL }

    /// The 1Password items holding the keys (op://vault/item/field): the ones set in Settings, else the sync job's.
    /// Nil until someone sets them: there is no default item.
    static var userKeyRef: String? {
        get { keyRef(.user, stored: defaults.string(forKey: "UserKeyRef"), syncJobRef: syncJob()?["OLLO_SYNC_KEY_REF"]) }
        set { defaults.set(newValue, forKey: "UserKeyRef") }
    }

    static var syncKeyRef: String? {
        get { keyRef(.sync, stored: defaults.string(forKey: "SyncKeyRef"), syncJobRef: syncJob()?["OLLO_SYNC_KEY_REF"]) }
        set { defaults.set(newValue, forKey: "SyncKeyRef") }
    }

    /// A key's item: the one stored, else the sync job's (its user key is the item named alike), else none.
    static func keyRef(_ key: KeyName, stored: String?, syncJobRef: String?) -> String? {
        if let stored, !stored.isEmpty { return stored }
        guard let syncJobRef, !syncJobRef.isEmpty else { return nil }
        return key == .sync ? syncJobRef : syncJobRef.replacingOccurrences(of: "Ollo sync key", with: "Ollo user key")
    }

    /// The source for someone who used Ollo before there was a choice: their keys were in 1Password, at items
    /// they had set (or their sync job's). Nil: nothing to change. A new install has no items set, so it keeps the
    /// standard source for its mode.
    static func earlierSource(chosen: KeySource?, mode: Mode?, hasKeyRefs: Bool) -> KeySource? {
        chosen == nil && mode != nil && hasKeyRefs ? .onePassword : nil
    }

    /// This Mac's model server for summaries and Ask (any OpenAI-compatible API: LM Studio, Ollama, llama-server).
    /// Nil leaves the server's own default (LM Studio on localhost:1234).
    static var modelURL: String? {
        get { defaults.string(forKey: "ModelURL").flatMap { $0.isEmpty ? nil : $0 } }
        set { defaults.set(newValue, forKey: "ModelURL") }
    }

    static var model: String? {
        get { defaults.string(forKey: "Model").flatMap { $0.isEmpty ? nil : $0 } }
        set { defaults.set(newValue, forKey: "Model") }
    }

    /// Optional, on the same model server: an embedding model (search and follow-ups by meaning, not only by words).
    static var embeddingModel: String? {
        get { defaults.string(forKey: "EmbeddingModel").flatMap { $0.isEmpty ? nil : $0 } }
        set { defaults.set(newValue, forKey: "EmbeddingModel") }
    }

    /// Optional, on the same model server: a decision model answering /systemone (Nimble, through llama-server).
    static var decisionModel: String? {
        get { defaults.string(forKey: "DecisionModel").flatMap { $0.isEmpty ? nil : $0 } }
        set { defaults.set(newValue, forKey: "DecisionModel") }
    }

    /// Load the summary model only while it's needed (LM Studio): the server loads it with room for long meetings
    /// before a summary, and unloads it after ten idle minutes (Ollo:ModelOnDemand).
    static var modelOnDemand: Bool {
        get { defaults.bool(forKey: "ModelOnDemand") }
        set { defaults.set(newValue, forKey: "ModelOnDemand") }
    }

    /// Where the keys come from (Settings → General); nil: the standard one for the mode (KeySource.standard).
    static var keySource: KeySource? {
        get { defaults.string(forKey: "KeySource").flatMap(KeySource.init(rawValue:)) }
        set { defaults.set(newValue?.rawValue, forKey: "KeySource") }
    }

    /// Your microphone for Record, by name (the page lists the same inputs under the same names). Nil or empty: the
    /// Mac's default input.
    static var recordMic: String? {
        get { defaults.string(forKey: "RecordMic").flatMap { $0.isEmpty ? nil : $0 } }
        set { defaults.set(newValue, forKey: "RecordMic") }
    }

    /// Where Record hears the other people: "system" (everything this Mac plays), "none" (just the microphone), or an
    /// input's name (BlackHole). Nil: not chosen yet; Record asks the first time.
    static var recordCall: String? {
        get { defaults.string(forKey: "RecordCall").flatMap { $0.isEmpty ? nil : $0 } }
        set { defaults.set(newValue, forKey: "RecordCall") }
    }

    /// Accepts an https URL, or http only to this Mac, and keeps just its origin. A default port (:443, :80) is
    /// dropped, as WebKit drops it from the page's own addresses: kept, they wouldn't match.
    static func origin(_ text: String) -> URL? {
        guard var parts = URLComponents(string: text.trimmingCharacters(in: .whitespacesAndNewlines)),
              let scheme = parts.scheme?.lowercased(), let host = parts.host, !host.isEmpty else { return nil }
        let loopback = host == "127.0.0.1" || host == "localhost" || host == "::1"
        guard scheme == "https" || (scheme == "http" && loopback) else { return nil }
        parts.path = ""
        parts.query = nil
        parts.fragment = nil
        parts.user = nil
        parts.password = nil
        if parts.port == (scheme == "https" ? 443 : 80) { parts.port = nil }
        return parts.url
    }

    /// The sync job's settings (ops/mac/install.sh writes them), to start from on first launch.
    static func syncJob() -> [String: String]? {
        let plist = FileManager.default.homeDirectoryForCurrentUser.appendingPathComponent("Library/LaunchAgents/net.traxsharp.ollo.sync.plist")
        guard let dict = NSDictionary(contentsOf: plist) as? [String: Any] else { return nil }
        return dict["EnvironmentVariables"] as? [String: String]
    }

    /// The sync job's server, if it is installed.
    static var syncJobServer: URL? {
        syncJob()?["OLLO_URL"].flatMap { origin($0.replacingOccurrences(of: "/trax/graphql", with: "")) }
    }

    /// First launch: where should Ollo run? Nil if the person quits instead.
    @MainActor
    static func chooseMode() -> Mode? {
        let alert = NSAlert()
        alert.messageText = "Where should Ollo run?"
        let known = serverURL ?? syncJobServer
        alert.informativeText = """
        This Mac: transcribes and summarizes here, with your model server (LM Studio, Ollama). The first start \
        downloads the speech models, about 700 MB.

        A server: uses Ollo running on another machine on your tailnet\(known.map { ", such as \($0.host ?? "")" } ?? "").

        You can change this later in Settings.
        """
        alert.addButton(withTitle: "This Mac")
        alert.addButton(withTitle: "A Server…")
        alert.addButton(withTitle: "Quit")
        NSApp.activate()
        switch alert.runModal() {
        case .alertFirstButtonReturn:
            mode = .local
        case .alertSecondButtonReturn:
            guard askForServer() != nil else { return nil }
            mode = .remote
        default:
            return nil
        }
        return mode
    }

    @MainActor
    static func askForServer() -> URL? {
        let alert = NSAlert()
        alert.messageText = "Where is your Ollo server?"
        alert.informativeText = "Its address on your tailnet, such as https://ollo.example.ts.net"
        let field = NSTextField(frame: NSRect(x: 0, y: 0, width: 320, height: 24))
        field.placeholderString = "https://ollo.example.ts.net"
        field.stringValue = (serverURL ?? syncJobServer)?.absoluteString ?? ""
        alert.accessoryView = field
        alert.addButton(withTitle: "Connect")
        alert.addButton(withTitle: "Cancel")
        alert.window.initialFirstResponder = field
        NSApp.activate()
        while alert.runModal() == .alertFirstButtonReturn {
            if let url = origin(field.stringValue) {
                serverURL = url
                return url
            }
            alert.informativeText = "That isn't an https address. Use the server's address on your tailnet, such as https://ollo.example.ts.net"
        }
        return nil
    }
}
