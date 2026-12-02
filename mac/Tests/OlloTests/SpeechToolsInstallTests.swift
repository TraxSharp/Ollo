import Foundation
import Testing
@testable import Ollo

/// The speech tools are installed only as pinned: every download has its own hash, each archive is unpacked in a
/// folder of its own, and only pinned files (and a few known data files) are put in place. Anything else an archive
/// carries, such as an extra library next to the tools, never reaches the folder the server runs them from.
@MainActor @Suite struct SpeechToolsInstallTests {
    let fm = FileManager.default

    func temp() throws -> URL {
        let dir = fm.temporaryDirectory.appendingPathComponent("ollo-tests-\(UUID().uuidString)", isDirectory: true)
        try fm.createDirectory(at: dir, withIntermediateDirectories: true)
        return dir
    }

    /// A tar.bz2 of `files` (relative path → contents), made in a folder of its own.
    func archive(_ files: [String: String], in dir: URL, name: String) throws -> URL {
        let src = dir.appendingPathComponent("src-\(name)", isDirectory: true)
        for (path, text) in files {
            let url = src.appendingPathComponent(path)
            try fm.createDirectory(at: url.deletingLastPathComponent(), withIntermediateDirectories: true)
            try Data(text.utf8).write(to: url)
        }
        let out = dir.appendingPathComponent("\(name).tar.bz2")
        let p = Process()
        p.executableURL = URL(fileURLWithPath: "/usr/bin/tar")
        p.arguments = ["-cjf", out.path, "-C", src.path, "."]
        p.environment = ["COPYFILE_DISABLE": "1"]
        try p.run()
        p.waitUntilExit()
        #expect(p.terminationStatus == 0)
        return out
    }

    func sha(_ text: String, in dir: URL) throws -> String {
        let f = dir.appendingPathComponent(UUID().uuidString)
        try Data(text.utf8).write(to: f)
        return try SpeechTools.hash(f)
    }

    /// Two archives as sherpa-onnx's and a model's: the tools with an extra library planted beside them, and a model
    /// with its README and a stray file.
    func install(into dir: URL) async throws -> (dest: URL, pinned: [String: String]) {
        let tools = try archive(["sherpa-onnx-x/bin/sherpa-tool": "tool", "sherpa-onnx-x/lib/libgood.dylib": "good",
                                 "sherpa-onnx-x/lib/libevil.dylib": "evil", "sherpa-onnx-x/bin/libevil.dylib": "evil",
                                 "sherpa-onnx-x/include/c-api.h": "header"], in: dir, name: "tools")
        let model = try archive(["the-model/model.onnx": "weights", "the-model/README.md": "readme",
                                 "the-model/run.sh": "#!/bin/sh", "the-model/extra.dylib": "evil"], in: dir, name: "model")
        let items = [
            SpeechTools.Item(title: "Tools", url: tools, bytes: 1, sha256: try SpeechTools.hash(tools),
                             unpack: .tarBz2(rename: ("sherpa-onnx-x", "sherpa"))),
            SpeechTools.Item(title: "Model", url: model, bytes: 1, sha256: try SpeechTools.hash(model), unpack: .tarBz2(rename: nil)),
        ]
        let pinned = ["sherpa/bin/sherpa-tool": try sha("tool", in: dir), "sherpa/lib/libgood.dylib": try sha("good", in: dir),
                      "the-model/model.onnx": try sha("weights", in: dir)]
        let support = dir.appendingPathComponent("support", isDirectory: true)
        let dest = support.appendingPathComponent("stt", isDirectory: true)
        try await SpeechTools.install(items: items, pinned: pinned, known: ["the-model/README.md"], support: support, destination: dest,
                                      fetch: { url, _ in
                                          let copy = FileManager.default.temporaryDirectory.appendingPathComponent(UUID().uuidString)
                                          try FileManager.default.copyItem(at: url, to: copy)
                                          return copy
                                      }, progress: { _, _ in })
        return (dest, pinned)
    }

    @Test func onlyPinnedAndKnownFilesAreInstalled() async throws {
        let dir = try temp()
        defer { try? fm.removeItem(at: dir) }
        let (dest, pinned) = try await install(into: dir)
        for path in pinned.keys { #expect(fm.fileExists(atPath: dest.appendingPathComponent(path).path), "\(path) missing") }
        #expect(fm.fileExists(atPath: dest.appendingPathComponent("the-model/README.md").path))
        for refused in ["sherpa/lib/libevil.dylib", "sherpa/bin/libevil.dylib", "sherpa/include", "the-model/run.sh", "the-model/extra.dylib"] {
            #expect(!fm.fileExists(atPath: dest.appendingPathComponent(refused).path), "\(refused) was let through")
        }
        #expect(SpeechTools.ready(root: dest, pinned: pinned))
    }

    @Test func readyChecksTheToolsAgain() async throws {
        let dir = try temp()
        defer { try? fm.removeItem(at: dir) }
        let (dest, pinned) = try await install(into: dir)
        #expect(SpeechTools.ready(root: dest, pinned: pinned))

        // A library dropped next to the tools after the install.
        let planted = dest.appendingPathComponent("sherpa/lib/libplanted.dylib")
        try Data("evil".utf8).write(to: planted)
        #expect(!SpeechTools.ready(root: dest, pinned: pinned))
        try fm.removeItem(at: planted)
        #expect(SpeechTools.ready(root: dest, pinned: pinned))

        // A tool changed in place, keeping its size.
        try Data("TOOL".utf8).write(to: dest.appendingPathComponent("sherpa/bin/sherpa-tool"))
        #expect(!SpeechTools.ready(root: dest, pinned: pinned))
    }

    @Test func aFolderFromBeforeKeepsOnlyWhatIsPinned() async throws {
        let dir = try temp()
        defer { try? fm.removeItem(at: dir) }
        let (dest, pinned) = try await install(into: dir)
        // As the install before this one left it: everything the archives carried.
        for extra in ["sherpa/bin/sherpa-onnx-microphone", "sherpa/lib/libextra.dylib", "sherpa/include/sherpa/c-api.h", "the-model/test_wavs/en.wav"] {
            let url = dest.appendingPathComponent(extra)
            try fm.createDirectory(at: url.deletingLastPathComponent(), withIntermediateDirectories: true)
            try Data("x".utf8).write(to: url)
        }
        #expect(!SpeechTools.ready(root: dest, pinned: pinned))
        SpeechTools.prune(root: dest, pinned: pinned, known: ["the-model/README.md"])
        #expect(SpeechTools.ready(root: dest, pinned: pinned))
        for gone in ["sherpa/bin/sherpa-onnx-microphone", "sherpa/lib/libextra.dylib", "sherpa/include", "the-model/test_wavs"] {
            #expect(!fm.fileExists(atPath: dest.appendingPathComponent(gone).path))
        }
        #expect(fm.fileExists(atPath: dest.appendingPathComponent("the-model/README.md").path))
    }

    @Test func aDownloadThatDoesntMatchItsPinIsRefused() async throws {
        let dir = try temp()
        defer { try? fm.removeItem(at: dir) }
        let model = try archive(["the-model/model.onnx": "weights"], in: dir, name: "model")
        let item = SpeechTools.Item(title: "Model", url: model, bytes: 1, sha256: String(repeating: "0", count: 64), unpack: .tarBz2(rename: nil))
        let support = dir.appendingPathComponent("support", isDirectory: true)
        let dest = support.appendingPathComponent("stt", isDirectory: true)
        await #expect(throws: SpeechTools.Failure.self) {
            try await SpeechTools.install(items: [item], pinned: ["the-model/model.onnx": try sha("weights", in: dir)], known: [],
                                          support: support, destination: dest, fetch: { url, _ in url }, progress: { _, _ in })
        }
        #expect(!fm.fileExists(atPath: dest.path))
    }

    @Test func everyDownloadHasItsOwnPin() {
        for item in SpeechTools.items {
            let pin = item.sha256 as String?
            #expect(pin?.count == 64 && pin?.allSatisfy(\.isHexDigit) == true, "\(item.title) has no pin")
        }
    }
}
