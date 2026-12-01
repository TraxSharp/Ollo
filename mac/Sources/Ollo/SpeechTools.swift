import CryptoKit
import Foundation

/// The speech tools and models for "This Mac" mode, downloaded once into Paths.stt rather than shipped in the app.
/// Pinned like the server image's (ops/docker/Dockerfile): every file is checked against a hash that ships with the
/// app (models.sha256, the same file the image uses, and stt-macos.sha256 for the macOS tools), and the folder is
/// only put in place once all of it checks out. Anything that doesn't match is thrown away, never run. Nothing is
/// downloaded until someone has said yes (SpeechConsent).
enum SpeechTools {
    struct Failure: LocalizedError {
        let message: String
        var errorDescription: String? { message }
    }

    /// One download: unpacked (tar.bz2 or zip) into a folder of stt, or saved as one file; its own hash if pinned.
    /// `bytes`: its size, shown before the download (a file of another size fails its hash anyway).
    struct Item {
        let title: String
        let url: URL
        let bytes: Int64
        let sha256: String?
        let unpack: Unpack
        enum Unpack { case tarBz2(rename: (from: String, to: String)?), zip(into: String), file(String) }
    }

    private static let releases = "https://github.com/k2-fsa/sherpa-onnx/releases/download"
    private static let ffmpeg = "https://ffmpeg.martin-riedl.de/download/macos/arm64/1795207104_9.1"

    static let items: [Item] = [
        Item(title: "Speech tools (sherpa-onnx 2.0.3)",
             url: URL(string: "\(releases)/v2.0.3/sherpa-onnx-v2.0.3-osx-arm64-shared-no-tts.tar.bz2")!, bytes: 20_241_643,
             sha256: "611aee84500fbc8a1295c05c15afeefa74380602ddc1a212e8a703cfe76981fd",
             unpack: .tarBz2(rename: ("sherpa-onnx-v2.0.3-osx-arm64-shared-no-tts", "sherpa"))),
        Item(title: "Audio converter (ffmpeg 9.1)", url: URL(string: "\(ffmpeg)/ffmpeg.zip")!, bytes: 28_623_086,
             sha256: "1f66e9a690a7f1c9e60b012379f8869c11818d1797f45b21dbb2f2564ba61ae1", unpack: .zip(into: "ffmpeg")),
        Item(title: "Audio reader (ffprobe 9.1)", url: URL(string: "\(ffmpeg)/ffprobe.zip")!, bytes: 28_541_295,
             sha256: "6ef2df5f575042923a28537ab37adf936f28bf3e7b85de23a1447ed447ec1dbd", unpack: .zip(into: "ffmpeg")),
        Item(title: "Speech model (Parakeet TDT 0.6B v3)",
             url: URL(string: "\(releases)/asr-models/sherpa-onnx-nemo-parakeet-tdt-0.6b-v3-int8.tar.bz2")!, bytes: 487_211_443,
             sha256: nil, unpack: .tarBz2(rename: nil)),
        Item(title: "Speaker model (pyannote 3.0)",
             url: URL(string: "\(releases)/speaker-segmentation-models/sherpa-onnx-pyannote-segmentation-3-0.tar.bz2")!, bytes: 6_958_444,
             sha256: nil, unpack: .tarBz2(rename: nil)),
        Item(title: "Voice model (CAM++)",
             url: URL(string: "\(releases)/speaker-recongition-models/3dspeaker_speech_campplus_sv_en_voxceleb_16k.onnx")!, bytes: 29_596_979,
             sha256: nil, unpack: .file("3dspeaker_speech_campplus_sv_en_voxceleb_16k.onnx")),
        Item(title: "Voice activity model (Silero)", url: URL(string: "\(releases)/asr-models/silero_vad.onnx")!, bytes: 643_854,
             sha256: nil, unpack: .file("silero_vad.onnx")),
    ]

    /// What the download fetches, from where, and how much.
    static var plan: DownloadPlan {
        DownloadPlan(items: items.map { .init(title: $0.title, host: $0.url.host ?? "", bytes: $0.bytes) }, destination: Paths.stt)
    }

    /// What starting Ollo on this Mac does about the speech tools.
    enum Next: Equatable { case ready, download, ask, skip }

    /// Ready tools are used, whatever was answered; otherwise a yes downloads them, a Not Now skips them, and no
    /// answer yet asks.
    static func next(ready: Bool, consent: SpeechConsent?) -> Next {
        if ready { return .ready }
        switch consent {
        case .granted: return .download
        case .declined: return .skip
        case nil: return .ask
        }
    }

    /// Every file the server uses, with its hash: relative path → sha256.
    static func pinned() throws -> [String: String] {
        var all: [String: String] = [:]
        for name in ["models", "stt-macos"] {
            guard let url = Bundle.main.url(forResource: name, withExtension: "sha256"),
                  let text = try? String(contentsOf: url, encoding: .utf8) else {
                throw Failure(message: "\(name).sha256 is missing from the app. Rebuild it with mac/build.sh.")
            }
            for line in text.split(separator: "\n") {
                let parts = line.split(separator: " ", maxSplits: 1).map { $0.trimmingCharacters(in: .whitespaces) }
                if parts.count == 2 { all[parts[1]] = parts[0].lowercased() }
            }
        }
        return all
    }

    /// The marker written once a folder has been checked: the pinned list it was checked against.
    private static func signature(_ pinned: [String: String]) -> String {
        pinned.keys.sorted().map { "\(pinned[$0]!)  \($0)" }.joined(separator: "\n")
    }

    /// True when Paths.stt was checked against this app's pins and every file is still there.
    static func ready() -> Bool {
        guard let pinned = try? pinned(),
              let mark = try? String(contentsOf: Paths.stt.appendingPathComponent(".checked"), encoding: .utf8),
              mark == signature(pinned) else { return false }
        return pinned.keys.allSatisfy { FileManager.default.fileExists(atPath: Paths.stt.appendingPathComponent($0).path) }
    }

    /// Downloads, unpacks and checks everything into a fresh folder, then swaps it in. `progress` gets a line of text
    /// and a fraction (0...1) as it goes.
    static func install(progress: @escaping @MainActor (String, Double) -> Void) async throws {
        let pinned = try pinned()
        let fm = FileManager.default
        try fm.createDirectory(at: Paths.support, withIntermediateDirectories: true)
        let staging = Paths.support.appendingPathComponent("stt.partial", isDirectory: true)
        try? fm.removeItem(at: staging)
        try fm.createDirectory(at: staging, withIntermediateDirectories: true)
        defer { try? fm.removeItem(at: staging) }

        for (n, item) in items.enumerated() {
            let step = "\(item.title) — \(n + 1) of \(items.count)"
            let file = try await Downloader.fetch(item.url) { done, total in
                let part = total > 0 ? Double(done) / Double(total) : 0
                let mb = { (b: Int64) in String(format: "%.0f MB", Double(b) / 1_048_576) }
                await progress("\(step): \(mb(done))\(total > 0 ? " of \(mb(total))" : "")", (Double(n) + part) / Double(items.count))
            }
            defer { try? fm.removeItem(at: file) }
            if let want = item.sha256, try hash(file) != want {
                throw Failure(message: "\(item.title) didn't match its pinned hash, so it was thrown away. Try again later.")
            }
            switch item.unpack {
            case .tarBz2(let rename):
                try run("/usr/bin/tar", ["-xjf", file.path, "-C", staging.path])
                if let rename { try fm.moveItem(at: staging.appendingPathComponent(rename.from), to: staging.appendingPathComponent(rename.to)) }
            case .zip(let folder):
                try run("/usr/bin/ditto", ["-x", "-k", file.path, staging.appendingPathComponent(folder).path])
            case .file(let name):
                try fm.moveItem(at: file, to: staging.appendingPathComponent(name))
            }
        }
        // Not needed, and not pinned: the model's sample recordings.
        try? fm.removeItem(at: staging.appendingPathComponent("sherpa-onnx-nemo-parakeet-tdt-0.6b-v3-int8/test_wavs"))

        await progress("Checking every file…", 1)
        for (path, want) in pinned {
            let url = staging.appendingPathComponent(path)
            guard fm.fileExists(atPath: url.path) else { throw Failure(message: "\(path) is missing from the download.") }
            guard try hash(url) == want else { throw Failure(message: "\(path) didn't match its pinned hash, so nothing was installed.") }
        }
        // The tools the server runs, executable whatever the archive said.
        for path in pinned.keys where path.hasPrefix("ffmpeg/") || path.hasPrefix("sherpa/bin/") {
            try fm.setAttributes([.posixPermissions: 0o755], ofItemAtPath: staging.appendingPathComponent(path).path)
        }
        // sherpa-onnx's tools and libraries are signed ad hoc. They run only because they carry no quarantine flag:
        // with one, Gatekeeper would block them the first time the server runs them. URLSession, tar and ditto set
        // none today; any flag a later download path adds is cleared here, only after every hash has matched. They run
        // as the server's child processes, never loaded into it (it has its own copies), so its signature never covers them.
        try clearQuarantine(staging)
        try signature(pinned).write(to: staging.appendingPathComponent(".checked"), atomically: true, encoding: .utf8)
        try? fm.removeItem(at: Paths.stt)
        try fm.moveItem(at: staging, to: Paths.stt)
    }

    /// Removes the quarantine flag from a folder and everything in it (links themselves, never what they point to).
    static func clearQuarantine(_ folder: URL) throws {
        var paths = [folder.path]
        if let walk = FileManager.default.enumerator(atPath: folder.path) {
            while let relative = walk.nextObject() as? String { paths.append(folder.appendingPathComponent(relative).path) }
        }
        for path in paths where removexattr(path, "com.apple.quarantine", XATTR_NOFOLLOW) != 0 && errno != ENOATTR {
            throw Failure(message: "Couldn't clear the quarantine flag from \(path) (error \(errno)).")
        }
    }

    static func hash(_ url: URL) throws -> String {
        let handle = try FileHandle(forReadingFrom: url)
        defer { try? handle.close() }
        var sha = SHA256()
        while let chunk = try handle.read(upToCount: 4 << 20), !chunk.isEmpty { sha.update(data: chunk) }
        return sha.finalize().map { String(format: "%02x", $0) }.joined()
    }

    private static func run(_ tool: String, _ args: [String]) throws {
        let p = Process()
        p.executableURL = URL(fileURLWithPath: tool)
        p.arguments = args
        p.standardInput = FileHandle.nullDevice
        p.standardOutput = FileHandle.nullDevice
        p.standardError = FileHandle.nullDevice
        try p.run()
        p.waitUntilExit()
        guard p.terminationStatus == 0 else { throw Failure(message: "Couldn't unpack a download (\(tool) exited \(p.terminationStatus)).") }
    }
}

/// One download to a temporary file, with progress.
private final class Downloader: NSObject, URLSessionDownloadDelegate, @unchecked Sendable {
    private var continuation: CheckedContinuation<URL, Error>?
    private let onProgress: @Sendable (Int64, Int64) async -> Void
    private var lastReport = Date.distantPast

    private init(onProgress: @escaping @Sendable (Int64, Int64) async -> Void) { self.onProgress = onProgress }

    static func fetch(_ url: URL, progress: @escaping @Sendable (Int64, Int64) async -> Void) async throws -> URL {
        let d = Downloader(onProgress: progress)
        let session = URLSession(configuration: .ephemeral, delegate: d, delegateQueue: nil)
        defer { session.finishTasksAndInvalidate() }
        return try await withCheckedThrowingContinuation { c in
            d.continuation = c
            session.downloadTask(with: url).resume()
        }
    }

    func urlSession(_ s: URLSession, downloadTask: URLSessionDownloadTask, didWriteData _: Int64, totalBytesWritten: Int64, totalBytesExpectedToWrite: Int64) {
        guard Date().timeIntervalSince(lastReport) > 0.2 else { return }
        lastReport = Date()
        let report = onProgress
        Task { await report(totalBytesWritten, totalBytesExpectedToWrite) }
    }

    func urlSession(_ s: URLSession, downloadTask: URLSessionDownloadTask, didFinishDownloadingTo location: URL) {
        // The temporary file is removed when this returns, so it is moved somewhere of our own first.
        let keep = FileManager.default.temporaryDirectory.appendingPathComponent(UUID().uuidString)
        if let status = (downloadTask.response as? HTTPURLResponse)?.statusCode, status != 200 {
            continuation?.resume(throwing: SpeechTools.Failure(message: "\(downloadTask.originalRequest?.url?.host ?? "The server") answered \(status)."))
        } else if (try? FileManager.default.moveItem(at: location, to: keep)) != nil {
            continuation?.resume(returning: keep)
        } else {
            continuation?.resume(throwing: SpeechTools.Failure(message: "Couldn't keep a download."))
        }
        continuation = nil
    }

    func urlSession(_ s: URLSession, task: URLSessionTask, didCompleteWithError error: Error?) {
        if let error {
            continuation?.resume(throwing: error)
            continuation = nil
        }
    }
}
