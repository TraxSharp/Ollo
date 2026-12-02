import Foundation
import Testing
@testable import Ollo

/// What Uninstall says it does with the keys and the notes repo's token.
@Suite struct UninstallTests {
    @Test func saysWhatHappensToTheKeysForEachSource() {
        #expect(Storage.keysOnUninstall(.keychain).contains("removed"))
        #expect(Storage.keysOnUninstall(.command).contains("stay"))
        for source in KeySource.allCases {
            #expect(!Storage.keysOnUninstall(source).isEmpty)
        }
    }

    @Test func saysWhatHappensToTheGitToken() {
        #expect(Storage.gitTokenOnUninstall(remote: nil, appSaved: false) == nil)
        #expect(Storage.gitTokenOnUninstall(remote: "git@git.example.com:me/notes.git", appSaved: false) == nil)
        let saved = Storage.gitTokenOnUninstall(remote: "https://git.example.com/me/notes.git", appSaved: true)
        #expect(saved?.contains("removed") == true)
        let theirs = Storage.gitTokenOnUninstall(remote: "https://me:tok@git.example.com/me/notes.git", appSaved: false)
        #expect(theirs?.contains("stays") == true)
        #expect(theirs?.contains("tok") == false)
    }
}

/// Uninstall and Clear Logs leave nothing of Ollo's behind but what they say stays.
@Suite struct UninstallLeftoverTests {
    func temp() throws -> URL {
        let dir = FileManager.default.temporaryDirectory.appendingPathComponent("ollo-tests-\(UUID().uuidString)", isDirectory: true)
        try FileManager.default.createDirectory(at: dir, withIntermediateDirectories: true)
        return dir
    }

    @Test func uninstallFindsWhatWebKitAndURLSessionKept() throws {
        let home = try temp()
        defer { try? FileManager.default.removeItem(at: home) }
        let id = "net.traxsharp.ollo"
        let places = ["Library/WebKit/\(id)", "Library/Caches/\(id)", "Library/HTTPStorages/\(id)"]
        for place in places {
            try FileManager.default.createDirectory(at: home.appendingPathComponent(place), withIntermediateDirectories: true)
        }
        let found = Storage.leftovers(home: home, id: id).map(\.path)
        for place in places { #expect(found.contains(home.appendingPathComponent(place).path)) }
        Storage.removeAll(Storage.leftovers(home: home, id: id))
        for place in places { #expect(!FileManager.default.fileExists(atPath: home.appendingPathComponent(place).path)) }
    }

    @Test func clearLogsClearsTheAppsLogToo() throws {
        let logs = try temp()
        defer { try? FileManager.default.removeItem(at: logs) }
        for name in ["server.log", "sync.log", "app.log", "app.log.1", "sync.log.1"] {
            try Data("a meeting's title\n".utf8).write(to: logs.appendingPathComponent(name))
        }
        Storage.clearLogs(in: logs)
        for name in ["server.log", "sync.log", "app.log"] {
            #expect((try? Data(contentsOf: logs.appendingPathComponent(name)))?.isEmpty ?? true, "\(name) wasn't cleared")
        }
        for name in ["app.log.1", "sync.log.1"] {
            #expect(!FileManager.default.fileExists(atPath: logs.appendingPathComponent(name).path))
        }
    }

    @Test func uninstallSaysWhatStays() {
        let text = Storage.keptOnUninstall(notes: "/Users/me/Ollo/notes")
        #expect(text.contains("/Users/me/Ollo/notes"))
        #expect(text.contains("git history"))
        #expect(text.contains("LM Studio's logs"))
        #expect(text.contains("backups"))
    }
}
