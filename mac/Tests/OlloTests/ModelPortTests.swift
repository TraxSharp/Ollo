import Darwin
import Foundation
import Testing
@testable import Ollo

/// The model server's port: whatever listens there on this Mac must run as this user.
@Suite struct ModelPortTests {
    @Test func aListenerOfOursIsOurs() throws {
        let (fd, port) = try TestHTTPServer.listener()
        defer { close(fd) }
        #expect(ModelPort.owner(port: port) == .me)
        try ModelPort.check("http://127.0.0.1:\(port)/v1")
        try ModelPort.check("http://localhost:\(port)/v1")
    }

    @Test func nothingListeningIsFine() throws {
        let (fd, port) = try TestHTTPServer.listener()
        close(fd)
        #expect(ModelPort.owner(port: port) == .nobody)
        try ModelPort.check("http://127.0.0.1:\(port)/v1")
    }

    @Test func aListenerThatIsntOursIsRefused() {
        #expect(ModelPort.decide(listening: true, mine: false) == .someoneElse)
        #expect(ModelPort.decide(listening: true, mine: true) == .me)
        #expect(ModelPort.decide(listening: false, mine: false) == .nobody)
    }
}
