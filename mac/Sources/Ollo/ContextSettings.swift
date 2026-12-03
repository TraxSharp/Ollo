import Foundation
import Security

/// Context sources (Settings → Connections): when someone in a live meeting names an issue or a pull request ("PR 238
/// in WidgetShop"), the server looks it up in GitHub or a context server and shows a card. Only the reference goes
/// out, never the transcript. The GitHub token comes from its own source (GitHubToken: none, the Keychain, or a
/// command, `gh auth token` unless changed) and is handed to the server on its stdin; the rest is in the app's defaults:
///   defaults write net.traxsharp.ollo ContextGitHubKeySource nothing|keychain|command   (command unless set)
///   defaults write net.traxsharp.ollo ContextGitHubKeyCommand 'gh auth token'            (the command source only)
///   defaults write net.traxsharp.ollo ContextGitHubOwners 'acme;me'          (empty: all the token's repos)
///   defaults write net.traxsharp.ollo ContextAliases 'shopfront=acme/WidgetShop;the app=me/Ollo'
///   defaults write net.traxsharp.ollo ContextServers -array https://tracker.example.org
/// Signing in to a context server happens in the page's Settings, not here.
enum ContextSettings {
    private static var defaults: UserDefaults { .standard }

    /// The command used when none was ever set: the GitHub CLI's, which prints the token it signed in with.
    static let defaultKeyCommand = "gh auth token"

    private static func text(_ key: String) -> String? {
        defaults.string(forKey: key).map { $0.trimmingCharacters(in: .whitespacesAndNewlines) }.flatMap { $0.isEmpty ? nil : $0 }
    }

    /// Where the GitHub token comes from; a command unless chosen otherwise.
    static var githubKeySource: KeySource {
        get { text("ContextGitHubKeySource").flatMap(KeySource.init(rawValue:)) ?? .command }
        set { defaults.set(newValue.rawValue, forKey: "ContextGitHubKeySource") }
    }

    /// The command that prints the GitHub token: `gh auth token` until another is set; nil once it is cleared.
    static var githubKeyCommand: String? {
        get { defaults.object(forKey: "ContextGitHubKeyCommand") == nil ? defaultKeyCommand : text("ContextGitHubKeyCommand") }
        set { defaults.set(newValue?.trimmingCharacters(in: .whitespacesAndNewlines) ?? "", forKey: "ContextGitHubKeyCommand") }
    }

    /// The accounts and organizations, `;`-separated; nil: every repository the token can read.
    static var githubOwners: String? {
        get { text("ContextGitHubOwners") }
        set { defaults.set(newValue.map(owners) ?? "", forKey: "ContextGitHubOwners") }
    }

    /// Spoken names for repositories, `words=owner/repo;...`.
    static var aliases: String? {
        get { text("ContextAliases") }
        set { defaults.set(newValue ?? "", forKey: "ContextAliases") }
    }

    /// The context servers' addresses, in order; empty: none.
    static var servers: [String] {
        get { (defaults.stringArray(forKey: "ContextServers") ?? []).map { $0.trimmingCharacters(in: .whitespacesAndNewlines) }.filter { !$0.isEmpty } }
        set { defaults.set(newValue, forKey: "ContextServers") }
    }

    /// Owners as typed (separated by `;`, commas, spaces or lines), as the server reads them: `a;b`.
    static func owners(_ typed: String) -> String {
        typed.split(whereSeparator: { $0 == ";" || $0 == "," || $0.isWhitespace }).map(String.init).joined(separator: ";")
    }

    /// Aliases typed one per line (or `;`-separated), as the server reads them: `words=owner/repo;...`. Blank lines
    /// and spaces around each part go.
    static func aliases(lines typed: String) -> String {
        typed.split(whereSeparator: { $0 == ";" || $0.isNewline }).compactMap { part -> String? in
            let line = part.trimmingCharacters(in: .whitespaces)
            guard !line.isEmpty else { return nil }
            guard let eq = line.firstIndex(of: "=") else { return line }
            let words = line[..<eq].trimmingCharacters(in: .whitespaces)
            let repo = line[line.index(after: eq)...].trimmingCharacters(in: .whitespaces)
            return "\(words)=\(repo)"
        }.joined(separator: ";")
    }

    /// Aliases one per line, for the Settings field.
    static func aliasLines(_ stored: String?) -> String {
        (stored ?? "").split(separator: ";").map { $0.trimmingCharacters(in: .whitespaces) }.filter { !$0.isEmpty }.joined(separator: "\n")
    }

    /// The aliases that aren't `spoken words=owner/repo`, to say which in Settings; empty when all are.
    static func badAliases(_ aliases: String) -> [String] {
        aliases.split(separator: ";").map(String.init).filter { alias in
            let parts = alias.split(separator: "=", maxSplits: 1, omittingEmptySubsequences: false)
            guard parts.count == 2, !parts[0].trimmingCharacters(in: .whitespaces).isEmpty else { return true }
            let repo = parts[1].split(separator: "/", omittingEmptySubsequences: false)
            return repo.count != 2 || repo.contains { $0.isEmpty || $0.contains(where: \.isWhitespace) }
        }
    }

    /// Addresses typed one per line (or separated by spaces or commas), as kept: in order, each once.
    static func servers(lines typed: String) -> [String] {
        var seen = Set<String>()
        return typed.split(whereSeparator: { $0 == "," || $0.isWhitespace }).map(String.init).filter { seen.insert($0.lowercased()).inserted }
    }

    /// Why a context server's address can't be used, or nil when it can: https:// with a host, or http:// only to this
    /// Mac or your own network (PrivateNetwork); never a user, password, query or fragment.
    static func serverRefusal(_ address: String) -> String? {
        let text = address.trimmingCharacters(in: .whitespacesAndNewlines)
        guard let parts = URLComponents(string: text), let scheme = parts.scheme?.lowercased(), let host = parts.host, !host.isEmpty,
              parts.user == nil, parts.password == nil, parts.query == nil, parts.fragment == nil else {
            return "\(text) isn't a web address. Type the server's address, such as https://tracker.example.org."
        }
        switch scheme {
        case "https": return nil
        case "http" where PrivateNetwork.allows(host: host): return nil
        case "http": return "\(text) is plain http:// on the internet. Use https://, or an address on this Mac or your own network."
        default: return "\(text) isn't a web address. Type the server's address, such as https://tracker.example.org."
        }
    }

    /// The server's arguments for the context sources as set: only those that aren't empty, and the context servers'
    /// addresses only those that can be used, numbered in order. The token isn't one: it goes on stdin.
    static func arguments(owners: String?, aliases: String?, servers: [String]) -> [String] {
        var args: [String] = []
        if let owners, !owners.isEmpty { args.append("--Ollo:Context:GitHub:Owners=\(owners)") }
        if let aliases, !aliases.isEmpty { args.append("--Ollo:Context:Aliases=\(aliases)") }
        let usable = servers.map { $0.trimmingCharacters(in: .whitespacesAndNewlines) }.filter { !$0.isEmpty && serverRefusal($0) == nil }
        for (n, url) in usable.enumerated() { args.append("--Ollo:Context:Servers:\(n):Url=\(url)") }
        return args
    }

    static var arguments: [String] {
        arguments(owners: githubOwners, aliases: aliases, servers: servers)
    }

    /// What a GitHub token looks like: 20 or more letters, digits and underscores (`gho_…`, `ghp_…`,
    /// `github_pat_…`, or a classic token's 40 hex digits). Anything else is not handed to the server.
    nonisolated static func looksLikeToken(_ token: String) -> Bool {
        token.count >= 20 && token.allSatisfy { $0.isASCII && ($0.isLetter || $0.isNumber || $0 == "_") }
    }

    /// The token sources' names in Settings.
    static func name(_ source: KeySource) -> String {
        switch source {
        case .nothing: "None: no GitHub cards"
        case .keychain: "This Mac's Keychain"
        case .command: "A command (such as gh auth token)"
        }
    }
}

/// The GitHub token for the context sources, from the source chosen for it (ContextSettings.githubKeySource). Never
/// logged, shown or put on a command line: LocalServer writes it to the server's stdin.
@MainActor
enum GitHubToken {
    /// The token, or nil when none is set (with the command source, the command's failure is an error).
    static func read() async throws -> String? {
        switch ContextSettings.githubKeySource {
        case .nothing: return nil
        case .keychain: return try Keychain.readGitHub()
        case .command:
            guard let command = ContextSettings.githubKeyCommand else { return nil }
            return try await run(command)
        }
    }

    /// Runs `command` and returns the token it printed, checked with ContextSettings.looksLikeToken.
    static func run(_ command: String) async throws -> String {
        try await KeyCommand.run(command, accepts: ContextSettings.looksLikeToken,
                                 expected: "a GitHub token (20 or more letters, digits and underscores)")
    }

    /// For the server's start: the token when there is one; else nil, and the server shows no GitHub cards (the reason
    /// goes to the app's log, never the token).
    static func forServer() async -> String? {
        guard ContextSettings.githubKeySource != .nothing else { return nil }
        do {
            guard let token = try await read(), !token.isEmpty else {
                Paths.note("No GitHub token \(ContextSettings.githubKeySource.from(.local)): meetings show no GitHub cards until there is one (Settings → Connections).")
                return nil
            }
            guard ContextSettings.looksLikeToken(token) else {
                Paths.note("The GitHub token in the Keychain doesn't look like one: meetings show no GitHub cards (Settings → Connections).")
                return nil
            }
            return token
        } catch {
            Paths.note("The GitHub token couldn't be read (\(error.localizedDescription)): meetings show no GitHub cards.")
            return nil
        }
    }
}

extension Keychain {
    private static var githubQuery: [String: Any] {
        [kSecClass as String: kSecClassGenericPassword, kSecAttrService as String: Flavor.name, kSecAttrAccount as String: "GitHub token"]
    }

    static func readGitHub() throws -> String? {
        var q = githubQuery
        q[kSecReturnData as String] = true
        q[kSecMatchLimit as String] = kSecMatchLimitOne
        var out: AnyObject?
        let status = SecItemCopyMatching(q as CFDictionary, &out)
        switch status {
        case errSecSuccess: return (out as? Data).flatMap { String(data: $0, encoding: .utf8) }
        case errSecItemNotFound: return nil
        default: throw Keys.Failure(message: "The Keychain didn't give Ollo the GitHub token (error \(status)).")
        }
    }

    static func saveGitHub(_ value: String) throws {
        SecItemDelete(githubQuery as CFDictionary)
        var q = githubQuery
        q[kSecValueData as String] = Data(value.utf8)
        q[kSecAttrLabel as String] = "Ollo GitHub token"
        q[kSecAttrAccessible as String] = kSecAttrAccessibleAfterFirstUnlockThisDeviceOnly
        let status = SecItemAdd(q as CFDictionary, nil)
        guard status == errSecSuccess else { throw Keys.Failure(message: "The Keychain didn't keep the GitHub token (error \(status)).") }
    }

    static func deleteGitHub() { SecItemDelete(githubQuery as CFDictionary) }
}
