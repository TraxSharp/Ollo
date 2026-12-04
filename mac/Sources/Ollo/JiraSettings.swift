import Foundation
import Security

/// Jira Cloud as a context source (Settings → Connections): its site, the Atlassian account's email, the projects
/// whose issues may be named, and an API token from its own source (none unless chosen, the Keychain, or a command),
/// handed to the server on its stdin like the GitHub token. The rest is in the app's defaults:
///   defaults write net.traxsharp.ollo ContextJiraUrl https://acme.atlassian.net
///   defaults write net.traxsharp.ollo ContextJiraEmail kim@example.org
///   defaults write net.traxsharp.ollo ContextJiraProjects 'WID;SHOP'       (empty: every project the account sees)
///   defaults write net.traxsharp.ollo ContextJiraKeySource nothing|keychain|command   (nothing unless set)
///   defaults write net.traxsharp.ollo ContextJiraKeyCommand 'op read op://Private/Jira/token'
enum JiraSettings {
    private static var defaults: UserDefaults { .standard }

    private static func text(_ key: String) -> String? {
        defaults.string(forKey: key).map { $0.trimmingCharacters(in: .whitespacesAndNewlines) }.flatMap { $0.isEmpty ? nil : $0 }
    }

    static var url: String? {
        get { text("ContextJiraUrl") }
        set { defaults.set(newValue?.trimmingCharacters(in: .whitespacesAndNewlines) ?? "", forKey: "ContextJiraUrl") }
    }

    static var email: String? {
        get { text("ContextJiraEmail") }
        set { defaults.set(newValue?.trimmingCharacters(in: .whitespacesAndNewlines) ?? "", forKey: "ContextJiraEmail") }
    }

    /// Project keys, `;`-separated; nil: every project the account sees.
    static var projects: String? {
        get { text("ContextJiraProjects") }
        set { defaults.set(newValue.map(ContextSettings.owners) ?? "", forKey: "ContextJiraProjects") }
    }

    /// Where the API token comes from; none until chosen.
    static var keySource: KeySource {
        get { text("ContextJiraKeySource").flatMap(KeySource.init(rawValue:)) ?? .nothing }
        set { defaults.set(newValue.rawValue, forKey: "ContextJiraKeySource") }
    }

    static var keyCommand: String? {
        get { text("ContextJiraKeyCommand") }
        set { defaults.set(newValue?.trimmingCharacters(in: .whitespacesAndNewlines) ?? "", forKey: "ContextJiraKeyCommand") }
    }

    /// Why the site can't be used, or nil when it can: an https:// address with a host and nothing else.
    static func siteRefusal(_ address: String) -> String? {
        let text = address.trimmingCharacters(in: .whitespacesAndNewlines)
        guard let parts = URLComponents(string: text), parts.scheme?.lowercased() == "https", let host = parts.host, !host.isEmpty,
              parts.user == nil, parts.password == nil, parts.query == nil, parts.fragment == nil, parts.path.isEmpty || parts.path == "/" else {
            return "\(text) isn't a Jira site's address. Type it as https://acme.atlassian.net."
        }
        return nil
    }

    /// The server's arguments for Jira: only with a usable site and an email. The token isn't one: it goes on stdin.
    static func arguments(url: String?, email: String?, projects: String?) -> [String] {
        guard let url, siteRefusal(url) == nil, let email, !email.isEmpty else { return [] }
        var args = ["--Ollo:Context:Jira:Url=\(url)", "--Ollo:Context:Jira:Email=\(email)"]
        if let projects, !projects.isEmpty { args.append("--Ollo:Context:Jira:Projects=\(projects)") }
        return args
    }

    static var arguments: [String] { arguments(url: url, email: email, projects: projects) }

    /// What an Atlassian API token looks like: 20 or more letters, digits, `_`, `-` and `=`, on one line.
    nonisolated static func looksLikeToken(_ token: String) -> Bool {
        token.count >= 20 && token.allSatisfy { $0.isASCII && ($0.isLetter || $0.isNumber || $0 == "_" || $0 == "-" || $0 == "=") }
    }

    static func name(_ source: KeySource) -> String {
        switch source {
        case .nothing: "None: no Jira cards"
        case .keychain: "This Mac's Keychain"
        case .command: "A command (your password manager)"
        }
    }
}

/// The Jira API token, from the source chosen for it. Never logged, shown or put on a command line.
@MainActor
enum JiraToken {
    static func read() async throws -> String? {
        switch JiraSettings.keySource {
        case .nothing: return nil
        case .keychain: return try Keychain.readJira()
        case .command:
            guard let command = JiraSettings.keyCommand else { return nil }
            return try await run(command)
        }
    }

    static func run(_ command: String) async throws -> String {
        try await KeyCommand.run(command, accepts: JiraSettings.looksLikeToken,
                                 expected: "an Atlassian API token (20 or more letters, digits, _, - and =)")
    }

    /// For the server's start: the token when Jira is set up and there is one; else nil (the reason goes to the log).
    static func forServer() async -> String? {
        guard JiraSettings.keySource != .nothing, !JiraSettings.arguments.isEmpty else { return nil }
        do {
            guard let token = try await read(), JiraSettings.looksLikeToken(token) else {
                Paths.note("No usable Jira API token \(JiraSettings.keySource.from(.local)): meetings show no Jira cards (Settings → Connections).")
                return nil
            }
            return token
        } catch {
            Paths.note("The Jira API token couldn't be read (\(error.localizedDescription)): meetings show no Jira cards.")
            return nil
        }
    }
}

extension Keychain {
    private static var jiraQuery: [String: Any] {
        [kSecClass as String: kSecClassGenericPassword, kSecAttrService as String: Flavor.name, kSecAttrAccount as String: "Jira token"]
    }

    static func readJira() throws -> String? {
        var q = jiraQuery
        q[kSecReturnData as String] = true
        q[kSecMatchLimit as String] = kSecMatchLimitOne
        var out: AnyObject?
        let status = SecItemCopyMatching(q as CFDictionary, &out)
        switch status {
        case errSecSuccess: return (out as? Data).flatMap { String(data: $0, encoding: .utf8) }
        case errSecItemNotFound: return nil
        default: throw Keys.Failure(message: "The Keychain didn't give Ollo the Jira token (error \(status)).")
        }
    }

    /// Forgets the Jira token: with Uninstall, and when Jira's token no longer comes from the Keychain.
    static func deleteJira() { SecItemDelete(jiraQuery as CFDictionary) }

    static func saveJira(_ value: String) throws {
        SecItemDelete(jiraQuery as CFDictionary)
        var q = jiraQuery
        q[kSecValueData as String] = Data(value.utf8)
        q[kSecAttrLabel as String] = "Ollo Jira token"
        q[kSecAttrAccessible as String] = kSecAttrAccessibleAfterFirstUnlockThisDeviceOnly
        let status = SecItemAdd(q as CFDictionary, nil)
        guard status == errSecSuccess else { throw Keys.Failure(message: "The Keychain didn't keep the Jira token (error \(status)).") }
    }
}
