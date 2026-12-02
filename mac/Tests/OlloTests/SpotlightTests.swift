import Foundation
import Testing
@testable import Ollo

/// Spotlight skips the meetings (transcripts and summaries), but not the notes vault, which is the person's own.
@Suite struct SpotlightTests {
    func temp() throws -> URL {
        let dir = FileManager.default.temporaryDirectory.appendingPathComponent("ollo-tests-\(UUID().uuidString)", isDirectory: true)
        try FileManager.default.createDirectory(at: dir, withIntermediateDirectories: true)
        return dir
    }

    @Test func spotlightSkipsTheMeetingsButNotTheNotes() throws {
        let support = try temp()
        defer { try? FileManager.default.removeItem(at: support) }
        let data = support.appendingPathComponent("data", isDirectory: true)
        try Paths.prepareData(data)
        #expect(FileManager.default.fileExists(atPath: data.appendingPathComponent(".metadata_never_index").path))
        // Done twice (every start): still there, nothing else changes.
        try Paths.prepareData(data)
        #expect(FileManager.default.fileExists(atPath: data.appendingPathComponent(".metadata_never_index").path))

        let home = try temp()
        defer { try? FileManager.default.removeItem(at: home) }
        Storage.secureFolders(home: home)
        #expect(!FileManager.default.fileExists(atPath: home.appendingPathComponent("Ollo/notes/.metadata_never_index").path))
    }
}
