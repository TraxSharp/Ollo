import Foundation
import Testing
@testable import Ollo

/// Updates are on only in a build that carries the key its updates are signed with.
@Suite struct UpdaterTests {
    @Test func onlyWithAFeedAndAKey() {
        let feed = "https://github.com/TraxSharp/Ollo/releases/latest/download/appcast.xml"
        #expect(Updater.isConfigured(["SUFeedURL": feed, "SUPublicEDKey": "pfIShU4dEXqPd5ObYNfDBiQWcXozk7estwzTnF9BamQ="]))
        #expect(!Updater.isConfigured(["SUFeedURL": feed]))
        #expect(!Updater.isConfigured(["SUFeedURL": feed, "SUPublicEDKey": "  "]))
        #expect(!Updater.isConfigured(["SUPublicEDKey": "pfIShU4dEXqPd5ObYNfDBiQWcXozk7estwzTnF9BamQ="]))
    }

    /// Sparkle's own info: no system profile is sent with the update check.
    @Test func theUpdateCheckSendsNoSystemProfile() throws {
        let plist = URL(fileURLWithPath: #filePath).deletingLastPathComponent().appendingPathComponent("../../Resources/Info.plist")
        let info = try #require(NSDictionary(contentsOf: plist) as? [String: Any])
        #expect(info["SUEnableSystemProfiling"] as? Bool == false)
    }

    /// The feed itself must carry the release key's signature (the release workflow signs it), so a feed someone
    /// else serves can't offer an update, show notes or point anywhere.
    @Test func theFeedMustBeSigned() throws {
        let plist = URL(fileURLWithPath: #filePath).deletingLastPathComponent().appendingPathComponent("../../Resources/Info.plist")
        let info = try #require(NSDictionary(contentsOf: plist) as? [String: Any])
        #expect(info["SURequireSignedFeed"] as? Bool == true)
    }
}

/// Sparkle fetches the feed with URLSession's default configuration, which uses the shared cookie storage: once
/// Ollo refuses cookies there, the update check neither keeps nor sends any (GitHub's included).
@Suite(.serialized) struct UpdaterCookieTests {
    @Test func theUpdateCheckKeepsAndSendsNoCookies() async throws {
        let server = try TestHTTPServer { _ in .init(headers: ["Set-Cookie": "_octo=GH1.1.123; Path=/; Max-Age=31536000"], body: "<rss/>") }
        defer { server.stop() }
        let storage = HTTPCookieStorage.shared
        let old = storage.cookieAcceptPolicy
        defer {
            storage.cookieAcceptPolicy = old
            for cookie in storage.cookies(for: server.url) ?? [] { storage.deleteCookie(cookie) }
        }
        // A cookie kept from before.
        storage.setCookie(HTTPCookie(properties: [.name: "logged_in", .value: "yes", .domain: "127.0.0.1", .path: "/",
                                                  .expires: Date().addingTimeInterval(3600)])!)

        Updater.refuseCookies(storage)

        let session = URLSession(configuration: .default) // as SPUDownloader makes it
        defer { session.invalidateAndCancel() }
        let feed = server.url.appendingPathComponent("appcast.xml")
        _ = try await session.data(from: feed)
        _ = try await session.data(from: feed)
        for request in server.requests { #expect(!request.lowercased().contains("\r\ncookie:"), "sent: \(request)") }
        #expect((storage.cookies(for: server.url) ?? []).isEmpty)
    }
}
