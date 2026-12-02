import Darwin
import Foundation
import Testing
@testable import Ollo

/// What Ollo keeps in ~/Ollo, and every file it makes, is readable by its owner only.
@Suite(.serialized) struct FolderTests {
    func temp() throws -> URL {
        let dir = FileManager.default.temporaryDirectory.appendingPathComponent("ollo-tests-\(UUID().uuidString)", isDirectory: true)
        try FileManager.default.createDirectory(at: dir, withIntermediateDirectories: true)
        return dir
    }

    func mode(_ url: URL) -> Int {
        ((try? FileManager.default.attributesOfItem(atPath: url.path)[.posixPermissions]) as? NSNumber)?.intValue ?? -1
    }

    @Test func ollosFoldersAreMadeForTheOwnerOnly() throws {
        let home = try temp()
        defer { try? FileManager.default.removeItem(at: home) }
        Storage.secureFolders(home: home)
        for folder in Storage.folders(home: home) {
            #expect(mode(folder) == 0o700, "\(folder.lastPathComponent): \(String(mode(folder), radix: 8))")
        }
    }

    @Test func looserFoldersAreTightened() throws {
        let home = try temp()
        defer { try? FileManager.default.removeItem(at: home) }
        for folder in Storage.folders(home: home) {
            try FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true, attributes: [.posixPermissions: 0o755])
        }
        let note = home.appendingPathComponent("Ollo/notes/a.md")
        try Data("a note".utf8).write(to: note)
        Storage.secureFolders(home: home)
        for folder in Storage.folders(home: home) { #expect(mode(folder) == 0o700) }
        #expect(try String(contentsOf: note, encoding: .utf8) == "a note")
    }

    @Test func newFilesAreTheOwnersOnly() throws {
        let dir = try temp()
        let before = umask(0o022)
        defer {
            umask(before)
            try? FileManager.default.removeItem(at: dir)
        }
        Storage.restrictNewFiles()
        let file = dir.appendingPathComponent("made")
        #expect(FileManager.default.createFile(atPath: file.path, contents: Data("x".utf8)))
        let folder = dir.appendingPathComponent("folder")
        try FileManager.default.createDirectory(at: folder, withIntermediateDirectories: false)
        #expect(mode(file) == 0o600)
        #expect(mode(folder) == 0o700)
    }
}
