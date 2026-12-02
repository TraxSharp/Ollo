import Foundation
import Testing
@testable import Ollo

/// The model server is on this Mac or a private network, by the same table as the server's: loopback, RFC 1918,
/// IPv6 ULA and link-local, Tailscale, .local names and Docker's host.docker.internal. Anything else is refused.
@Suite struct PrivateNetworkTests {
    static let allowed = [
        "127.0.0.1", "127.1.2.3", "::1", "localhost", "LOCALHOST",
        "10.0.0.1", "10.255.255.255", "172.16.0.1", "172.31.255.254", "192.168.0.10", "192.168.255.255",
        "fc00::1", "fd12:3456:789a::1", "fdff:ffff::1", "fe80::1", "febf::1",
        "100.64.0.1", "100.100.100.100", "100.127.255.255", "fd7a:115c:a1e0::1", "fd7a:115c:a1e0:ab12::1",
        "gpu.tail1234.ts.net", "GPU.TAIL1234.TS.NET.", "studio.local", "host.docker.internal",
        "::ffff:192.168.1.2", "::ffff:127.0.0.1",
    ]

    static let refused = [
        "8.8.8.8", "1.1.1.1", "11.0.0.1", "172.15.255.255", "172.32.0.1", "192.167.1.1", "192.169.0.1",
        "100.63.255.255", "100.128.0.0", "169.254.1.1", "0.0.0.0", "255.255.255.255",
        "2001:4860:4860::8888", "fec0::1", "fbff::1", "::", "::ffff:8.8.8.8",
        "api.openai.com", "example.com", "ts.net", "evil-ts.net", "local", "localhost.example.com", "lmstudio",
        "host.docker.internal.example.com", "",
    ]

    @Test(arguments: allowed) func allowedHosts(_ host: String) {
        #expect(PrivateNetwork.allows(host: host), "\(host) should be allowed")
    }

    @Test(arguments: refused) func refusedHosts(_ host: String) {
        #expect(!PrivateNetwork.allows(host: host), "\(host) should be refused")
    }

    @Test func addresses() {
        #expect(PrivateNetwork.allows(url: "http://localhost:1234/v1"))
        #expect(PrivateNetwork.allows(url: "http://127.0.0.1:11434/v1"))
        #expect(PrivateNetwork.allows(url: "http://[::1]:8080/v1"))
        #expect(PrivateNetwork.allows(url: "http://[fd7a:115c:a1e0::5]:1234/v1"))
        #expect(PrivateNetwork.allows(url: "https://gpu.tail1234.ts.net/v1"))
        #expect(PrivateNetwork.allows(url: "http://192.168.1.20:1234/v1"))
        #expect(!PrivateNetwork.allows(url: "https://api.openai.com/v1"))
        #expect(!PrivateNetwork.allows(url: "http://8.8.8.8:1234/v1"))
        #expect(!PrivateNetwork.allows(url: "http://user@8.8.8.8/v1"))
        #expect(!PrivateNetwork.allows(url: "ftp://127.0.0.1/v1"))
        #expect(!PrivateNetwork.allows(url: "not an address"))
    }

    /// The app's own words never promise more than this: the model may be on your own network.
    @Test func noSentenceSaysMeetingsNeverLeaveThisMac() throws {
        let sources = URL(fileURLWithPath: #filePath).deletingLastPathComponent().appendingPathComponent("../../Sources/Ollo")
        for file in try FileManager.default.contentsOfDirectory(at: sources, includingPropertiesForKeys: nil) where file.pathExtension == "swift" {
            let text = try String(contentsOf: file, encoding: .utf8)
            for claim in ["never leave this Mac", "Nothing leaves it", "never leaves this Mac", "Nothing leaves your"] {
                #expect(!text.contains(claim), "\(file.lastPathComponent) says “\(claim)”")
            }
        }
    }
}
