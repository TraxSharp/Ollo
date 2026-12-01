import Foundation
import Testing
@testable import Ollo

/// The server's address, as typed in Settings.
@Suite struct ConfigTests {
    @Test func keepsJustTheOrigin() {
        #expect(Config.origin("https://ollo.example.ts.net/trax?x=1#y")?.absoluteString == "https://ollo.example.ts.net")
        #expect(Config.origin("  https://u:p@ollo.example.ts.net:8443/  ")?.absoluteString == "https://ollo.example.ts.net:8443")
    }

    @Test func refusesPlainHttpExceptToThisMac() {
        #expect(Config.origin("http://ollo.example.ts.net") == nil)
        #expect(Config.origin("http://127.0.0.1:5410")?.absoluteString == "http://127.0.0.1:5410")
        #expect(Config.origin("ollo.example.ts.net") == nil)
    }
}
