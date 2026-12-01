import Darwin
import Foundation
import Testing
@testable import Ollo

/// The speech tools run without a quarantine flag: they are signed ad hoc, and Gatekeeper would block them.
@Suite struct QuarantineTests {
    @Test func theFlagIsClearedFromEveryFile() throws {
        let root = FileManager.default.temporaryDirectory.appendingPathComponent("ollo-quarantine-\(UUID().uuidString)", isDirectory: true)
        defer { try? FileManager.default.removeItem(at: root) }
        let bin = root.appendingPathComponent("sherpa/bin", isDirectory: true)
        try FileManager.default.createDirectory(at: bin, withIntermediateDirectories: true)
        let tool = bin.appendingPathComponent("tool")
        let plain = root.appendingPathComponent("plain")
        try Data("x".utf8).write(to: tool)
        try Data("y".utf8).write(to: plain)
        let flag = Array("0081;00000000;Test;".utf8)
        for url in [tool, bin, root] {
            #expect(setxattr(url.path, "com.apple.quarantine", flag, flag.count, 0, XATTR_NOFOLLOW) == 0)
        }

        try SpeechTools.clearQuarantine(root)

        for url in [tool, bin, root, plain] {
            #expect(getxattr(url.path, "com.apple.quarantine", nil, 0, 0, XATTR_NOFOLLOW) == -1, "\(url.path)")
        }
    }
}
