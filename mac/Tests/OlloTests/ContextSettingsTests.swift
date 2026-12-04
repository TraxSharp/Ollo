import Foundation
import Testing
@testable import Ollo

/// The context sources' settings, as the server is handed them: only what is set, the context servers' addresses only
/// those that can be used (numbered in order), and the GitHub token only ever on stdin.
@Suite struct ContextSettingsTests {
    static let token = "gho_" + String(repeating: "A1b2", count: 9)

    @Test func nothingSet_givesTheServerNoContextArguments() {
        #expect(ContextSettings.arguments(owners: nil, aliases: nil, servers: []).isEmpty)
        #expect(ContextSettings.arguments(owners: "", aliases: "", servers: ["  "]).isEmpty)
    }

    @Test func whatIsSet_becomesTheServersSettings_neverTheToken() {
        let args = ContextSettings.arguments(owners: "acme;me", aliases: "widgets=acme/Widgets;the app=me/Ollo",
                                             servers: ["https://tracker.example.org", "http://localhost:5410"])
        #expect(args == ["--Ollo:Context:GitHub:Owners=acme;me",
                         "--Ollo:Context:Aliases=widgets=acme/Widgets;the app=me/Ollo",
                         "--Ollo:Context:Servers:0:Url=https://tracker.example.org",
                         "--Ollo:Context:Servers:1:Url=http://localhost:5410"])
        #expect(!args.joined().contains("Token"))
    }

    @Test func onlyTheNonEmptyOnes() {
        #expect(ContextSettings.arguments(owners: nil, aliases: nil, servers: ["http://localhost:5410"]) == ["--Ollo:Context:Servers:0:Url=http://localhost:5410"])
        #expect(ContextSettings.arguments(owners: "me", aliases: nil, servers: []) == ["--Ollo:Context:GitHub:Owners=me"])
    }

    @Test func aServerAddressThatCantBeUsed_isLeftOut_andTheRestKeepTheirOrder() {
        #expect(ContextSettings.arguments(owners: nil, aliases: nil, servers: ["http://tracker.example.org"]).isEmpty)
        #expect(ContextSettings.arguments(owners: nil, aliases: nil, servers: ["http://tracker.example.org", "https://tracker.example.org"])
            == ["--Ollo:Context:Servers:0:Url=https://tracker.example.org"])
    }

    @Test func serverAddresses_typedOnePerLine_areKeptInOrder_eachOnce() {
        #expect(ContextSettings.servers(lines: "https://tracker.example.org\n\n  http://localhost:5410  \nhttps://Tracker.example.org\n")
            == ["https://tracker.example.org", "http://localhost:5410"])
        #expect(ContextSettings.servers(lines: "https://a.example.org, https://b.example.org") == ["https://a.example.org", "https://b.example.org"])
        #expect(ContextSettings.servers(lines: "  \n").isEmpty)
    }

    @Test func aServer_isHttps_orHttpOnlyOnThisMacOrYourOwnNetwork() {
        for ok in ["https://tracker.example.org", "https://tracker.example.org:8443/", "http://localhost:5410", "http://127.0.0.1:8080",
                   "http://192.168.1.20", "http://10.0.0.5:9000", "http://tracker.tail1234.ts.net", "http://studio.local", "http://[::1]:5410"] {
            #expect(ContextSettings.serverRefusal(ok) == nil, "allowed: \(ok)")
        }
        for refused in ["http://tracker.example.org", "http://8.8.8.8", "ftp://tracker.example.org", "tracker.example.org",
                        "https://user:pw@tracker.example.org", "https://tracker.example.org/?key=x", "https://tracker.example.org/#x", "", "https://"] {
            #expect(ContextSettings.serverRefusal(refused) != nil, "refused: \(refused)")
        }
        #expect(ContextSettings.serverRefusal("http://tracker.example.org")?.contains("https://") == true)
    }

    @Test func owners_typedAnyWay_areSemicolonSeparated() {
        #expect(ContextSettings.owners("acme; me") == "acme;me")
        #expect(ContextSettings.owners(" a, b  c\nd ;; ") == "a;b;c;d")
        #expect(ContextSettings.owners("  ") == "")
    }

    @Test func aliases_onePerLine_becomeTheServersList_andBack() {
        let stored = ContextSettings.aliases(lines: "shopfront = acme/WidgetShop\n\n  the app=me/Ollo  \n")
        #expect(stored == "shopfront=acme/WidgetShop;the app=me/Ollo")
        #expect(ContextSettings.aliasLines(stored) == "shopfront=acme/WidgetShop\nthe app=me/Ollo")
        #expect(ContextSettings.aliasLines(nil) == "")
    }

    @Test func aliasesThatArentWordsAndARepository_areNamed() {
        #expect(ContextSettings.badAliases("shopfront=acme/WidgetShop;the app=me/Ollo").isEmpty)
        #expect(ContextSettings.badAliases("shopfront;=me/Ollo;x=Ollo;y=me/;z=me/Ol lo;w=a/b/c") == ["shopfront", "=me/Ollo", "x=Ollo", "y=me/", "z=me/Ol lo", "w=a/b/c"])
        #expect(ContextSettings.badAliases("").isEmpty)
    }

    @Test func aGitHubToken_isLettersDigitsAndUnderscores() {
        #expect(ContextSettings.looksLikeToken(Self.token))
        #expect(ContextSettings.looksLikeToken("github_pat_11ABCDEFG0123456789_abcdefghijklmnop"))
        #expect(ContextSettings.looksLikeToken(String(repeating: "a1", count: 20)))
        #expect(!ContextSettings.looksLikeToken("gho_short"))
        #expect(!ContextSettings.looksLikeToken(Self.token + " extra"))
        #expect(!ContextSettings.looksLikeToken(Self.token + "\nGitHub=x"))
        #expect(!ContextSettings.looksLikeToken("not logged in: run gh auth login"))
    }

    @Test func theTokenCommand_acceptsAGitHubToken_whichAnOlloKeyCheckWouldRefuse() async throws {
        #expect(try await KeyCommand.run("printf '\(Self.token)\\n'", accepts: ContextSettings.looksLikeToken, expected: "a GitHub token") == Self.token)
        await #expect(throws: KeyCommand.Failure.self) { try await KeyCommand.run("printf '\(Self.token)\\n'") }
        do {
            _ = try await KeyCommand.run("echo 'not logged in'", accepts: ContextSettings.looksLikeToken, expected: "a GitHub token")
            Issue.record("a line that isn't a token is refused")
        } catch let failure as KeyCommand.Failure {
            #expect(failure.message == "The first line the command printed isn't a GitHub token.")
            #expect(!failure.message.contains("not logged in"), "what it printed is never shown")
        }
    }

    @Test func theToken_goesOnStdin_withTheKeys_onlyWhenThereIsOne() {
        #expect(LocalServer.handover(userKey: "u", syncKey: "s", cloudKey: nil, githubToken: nil) == "Sync=s\nUser=u\n\n")
        #expect(LocalServer.handover(userKey: "u", syncKey: "s", cloudKey: nil, githubToken: "gho_1") == "Sync=s\nUser=u\nGitHub=gho_1\n\n")
        #expect(LocalServer.handover(userKey: "u", syncKey: "s", cloudKey: "sk-1", githubToken: "gho_1") == "Sync=s\nUser=u\nCloud=sk-1\nGitHub=gho_1\n\n")
    }

    @Test func jirasToken_goesOnStdin_afterGitHubs() {
        #expect(LocalServer.handover(userKey: "u", syncKey: "s", cloudKey: nil, githubToken: "gho_1", jiraToken: "ATATT3x-abc_def=1234567890")
            == "Sync=s\nUser=u\nGitHub=gho_1\nJira=ATATT3x-abc_def=1234567890\n\n")
    }

    @Test func jira_isPassedOn_onlyWithAnHttpsSiteAndAnEmail() {
        #expect(JiraSettings.arguments(url: "https://acme.atlassian.net", email: "kim@example.org", projects: "WID;SHOP")
            == ["--Ollo:Context:Jira:Url=https://acme.atlassian.net", "--Ollo:Context:Jira:Email=kim@example.org", "--Ollo:Context:Jira:Projects=WID;SHOP"])
        #expect(JiraSettings.arguments(url: "http://acme.atlassian.net", email: "kim@example.org", projects: nil).isEmpty)
        #expect(JiraSettings.arguments(url: "https://acme.atlassian.net/jira?x=1", email: "kim@example.org", projects: nil).isEmpty)
        #expect(JiraSettings.arguments(url: "https://acme.atlassian.net", email: nil, projects: nil).isEmpty)
    }

    @Test func aJiraToken_isOneLineOfTokenCharacters() {
        #expect(JiraSettings.looksLikeToken("ATATT3xFfGF0abc-def_ghi=12345"))
        #expect(!JiraSettings.looksLikeToken("short"))
        #expect(!JiraSettings.looksLikeToken("has a space in it, which no token has"))
    }

    @Test func theCommand_isGhAuthToken_untilAnotherIsSet() {
        #expect(ContextSettings.defaultKeyCommand == "gh auth token")
        #expect(ContextSettings.name(.nothing).contains("no GitHub cards"))
    }
}
