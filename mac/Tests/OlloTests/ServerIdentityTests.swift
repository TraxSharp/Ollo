import CryptoKit
import Foundation
import Testing
@testable import Ollo

/// Before the page or the sync job gets a key, the server proves it holds the user key: it answers a random nonce
/// with HMAC-SHA256(key, "ollo-identity:" + nonce), and nothing else on the port can.
@Suite struct ServerIdentityTests {
    static let key = "abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMN"

    /// Vectors from `openssl dgst -sha256 -hmac`, in base64url without padding.
    @Test func proofsMatchKnownVectors() {
        #expect(ServerIdentity.proof(key: Self.key, nonce: "AAECAwQFBgcICQoLDA0ODxAREhMUFRYXGBkaGxwdHh8")
                == "18rXB4QpFPRjqFfh3fZPEqwT3zF_snbtp6FCNAaC2JU")
        #expect(ServerIdentity.proof(key: "0123456789012345678901234567890123456789", nonce: "__________________________________________8")
                == "9qBMy3kg2aWv0jLAnVbiyovjrwu4mDd4BGe0w1L1kCY")
    }

    @Test func noncesAre32RandomBytesInBase64url() {
        let a = ServerIdentity.nonce(), b = ServerIdentity.nonce()
        #expect(a.count == 43)
        #expect(a != b)
        #expect(a.allSatisfy { $0.isLetter || $0.isNumber || $0 == "-" || $0 == "_" })
    }

    /// A stand-in for the server: answers /identity with a proof made with `key`.
    static func server(provingWith key: String) throws -> TestHTTPServer {
        try TestHTTPServer { request in
            guard request.hasPrefix("POST /identity "), let start = request.range(of: "\r\n\r\n"),
                  let body = try? JSONSerialization.jsonObject(with: Data(request[start.upperBound...].utf8)) as? [String: String],
                  let nonce = body["nonce"] else { return .init(status: 404) }
            let mac = HMAC<SHA256>.authenticationCode(for: Data("ollo-identity:\(nonce)".utf8), using: SymmetricKey(data: Data(key.utf8)))
            let proof = Data(mac).base64EncodedString().replacingOccurrences(of: "+", with: "-")
                .replacingOccurrences(of: "/", with: "_").replacingOccurrences(of: "=", with: "")
            return .init(headers: ["Content-Type": "application/json"], body: "{\"proof\":\"\(proof)\"}")
        }
    }

    @Test func ourServerPasses() async throws {
        let server = try Self.server(provingWith: Self.key)
        defer { server.stop() }
        try await ServerIdentity.verify(server: server.url, key: Self.key)
        let request = try #require(server.requests.first)
        #expect(request.contains("\"key\":\"user\""))
        #expect(!request.contains(Self.key))
    }

    @Test func anotherServerFailsAndNeverGetsTheKey() async throws {
        let server = try Self.server(provingWith: "someone else's key, not ours at all.....")
        defer { server.stop() }
        await #expect(throws: ServerIdentity.Failure.self) { try await ServerIdentity.verify(server: server.url, key: Self.key) }
        #expect(server.requests.count == 1)
        for request in server.requests { #expect(!request.contains(Self.key)) }
    }

    @Test func somethingThatDoesntAnswerFails() async throws {
        let server = try TestHTTPServer { _ in .init(status: 404) }
        defer { server.stop() }
        await #expect(throws: ServerIdentity.Failure.self) { try await ServerIdentity.verify(server: server.url, key: Self.key) }
        let nothing = try TestHTTPServer { _ in .init() }
        let url = nothing.url
        nothing.stop()
        await #expect(throws: ServerIdentity.Failure.self) { try await ServerIdentity.verify(server: url, key: Self.key) }
    }
}

/// When the server stops, the window shows the app's status page at once (so the page stops sending its key) and
/// the sync job stops.
@MainActor @Suite struct ServerStoppedTests {
    @Test func theWindowShowsTheStatusPageAtOnce() throws {
        let main = MainWindow()
        let sync = SyncJob()
        let server = LocalServer(pidFile: FileManager.default.temporaryDirectory.appendingPathComponent("ollo-test-\(UUID().uuidString).pid"))
        AppDelegate.watch(server, main: main, sync: sync)
        main.load(server: URL(string: "http://127.0.0.1:5999")!, userKey: ServerIdentityTests.key)
        sync.start(url: URL(string: "http://127.0.0.1:5999")!)
        let p = Process()
        p.executableURL = URL(fileURLWithPath: "/usr/bin/true")
        try server.track(p, userKey: "u", syncKey: "s")
        p.waitUntilExit()
        server.ended(p, status: 1, userKey: "u", syncKey: "s")
        #expect(main.server == nil)
        #expect(!sync.isActive)
        sync.stop()
        Task { await server.stop() }
    }
}
