import AppKit

/// The app's settings, in its defaults (net.ollo.app). None of them is a secret: the keys themselves are only ever
/// read from 1Password (OnePassword.read), and these hold only where to find them.
///   defaults write net.ollo.app ServerURL https://ollo.<tailnet>.ts.net
///   defaults write net.ollo.app UserKeyRef "op://Private/Ollo user key/password"
///   defaults write net.ollo.app OpPath /opt/homebrew/bin/op
enum Config {
    private static var defaults: UserDefaults { .standard }

    static var opPath: String? { defaults.string(forKey: "OpPath") }

    /// The server, as scheme://host[:port]. Set once; on first launch it is taken from the sync job's LaunchAgent if
    /// that is installed, or asked for.
    static var serverURL: URL? {
        get { defaults.string(forKey: "ServerURL").flatMap(origin) }
        set { defaults.set(newValue?.absoluteString, forKey: "ServerURL") }
    }

    static var userKeyRef: String {
        defaults.string(forKey: "UserKeyRef") ?? syncJobKeyRef()?.replacingOccurrences(of: "Ollo sync key", with: "Ollo user key")
            ?? "op://Private/Ollo user key/password"
    }

    /// Accepts an https URL, or http only to this Mac, and keeps just its origin.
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
        return parts.url
    }

    /// The installed sync job's settings (ops/mac/install.sh writes them), to start from on first launch.
    private static func syncJob() -> [String: String]? {
        let plist = FileManager.default.homeDirectoryForCurrentUser.appendingPathComponent("Library/LaunchAgents/net.ollo.sync.plist")
        guard let dict = NSDictionary(contentsOf: plist) as? [String: Any] else { return nil }
        return dict["EnvironmentVariables"] as? [String: String]
    }

    private static func syncJobKeyRef() -> String? { syncJob()?["OLLO_SYNC_KEY_REF"] }

    /// The server's address: the saved one, else the sync job's, else asked for. Nil if the person cancels.
    @MainActor
    static func resolveServer() -> URL? {
        if let saved = serverURL { return saved }
        if let fromJob = syncJob()?["OLLO_URL"].flatMap({ origin($0.replacingOccurrences(of: "/trax/graphql", with: "")) }) {
            serverURL = fromJob
            return fromJob
        }
        return askForServer()
    }

    @MainActor
    static func askForServer() -> URL? {
        let alert = NSAlert()
        alert.messageText = "Where is your Ollo server?"
        alert.informativeText = "Its address on your tailnet, such as https://ollo.example.ts.net"
        let field = NSTextField(frame: NSRect(x: 0, y: 0, width: 320, height: 24))
        field.placeholderString = "https://ollo.example.ts.net"
        field.stringValue = serverURL?.absoluteString ?? ""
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
