import Foundation
import Testing
@testable import Ollo

/// What Acknowledgements shows: Ollo's own license, then the notices of everything it bundles.
@Suite struct AcknowledgementsTests {
    @Test func showsTheLicenseThenTheNotices() throws {
        let folder = FileManager.default.temporaryDirectory.appendingPathComponent("ollo-ack-\(UUID().uuidString)", isDirectory: true)
        try FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true)
        defer { try? FileManager.default.removeItem(at: folder) }
        try "MIT License\nCopyright".write(to: folder.appendingPathComponent("LICENSE"), atomically: true, encoding: .utf8)
        try "# Third-party notices\nReact: MIT".write(to: folder.appendingPathComponent("THIRD_PARTY_NOTICES.md"), atomically: true, encoding: .utf8)

        let text = Acknowledgements.text(in: folder)

        let license = try #require(text.range(of: "MIT License"))
        let notices = try #require(text.range(of: "React: MIT"))
        #expect(license.lowerBound < notices.lowerBound)
    }

    @Test func saysSoWhenABuildHasNone() {
        let text = Acknowledgements.text(in: URL(fileURLWithPath: "/nonexistent-\(UUID().uuidString)"))
        #expect(text.contains("github.com/TraxSharp/Ollo"))
    }
}
