import CryptoKit
import Foundation

/// The speech tools and models for "This Mac" mode, downloaded once into Paths.stt rather than shipped in the app.
/// Pinned like the server image's (ops/docker/Dockerfile): every file is checked against a hash that ships with the
/// app (models.sha256, the same file the image uses, and stt-macos.sha256 for the macOS tools), and so is every
/// download as a whole. Each archive is unpacked in a folder of its own, and only the pinned files (and a few known
/// data files: READMEs, a licence) are taken from it; anything else it carries is left behind. The folder is only put
/// in place once all of it checks out, and ready() checks the tools and libraries again before the server runs
/// them. Anything that doesn't match is thrown away, never run. Nothing is downloaded until someone has said yes
/// (SpeechConsent).
enum SpeechTools {
    struct Failure: LocalizedError {
        let message: String
        var errorDescription: String? { message }
    }

    /// One download, with its own pinned hash: unpacked (tar.bz2 or zip) into a folder of stt, or saved as one file.
    /// `bytes`: its size, shown before the download (a file of another size fails its hash anyway).
    struct Item {
        let title: String
        let url: URL
        let bytes: Int64
        let sha256: String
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
             sha256: "1495e91b59d7fc53ddca91f3431758ec99f8fa253fdb0e1e851be0f72b14b0f9", unpack: .tarBz2(rename: nil)),
        Item(title: "Speaker model (pyannote 3.0)",
             url: URL(string: "\(releases)/speaker-segmentation-models/sherpa-onnx-pyannote-segmentation-3-0.tar.bz2")!, bytes: 6_958_444,
             sha256: "24615ee884c897d9d2ba09bb4d30da6bb1b15e685065962db5b02e76e4996488", unpack: .tarBz2(rename: nil)),
        Item(title: "Voice model (CAM++)",
             url: URL(string: "\(releases)/speaker-recongition-models/3dspeaker_speech_campplus_sv_en_voxceleb_16k.onnx")!, bytes: 29_596_979,
             sha256: "98daf9bcf1c8abf3db374fec4c27a5eda7c58705bb3f180d057b085a72a88bb5", unpack: .file("3dspeaker_speech_campplus_sv_en_voxceleb_16k.onnx")),
        Item(title: "Voice activity model (Silero)", url: URL(string: "\(releases)/asr-models/silero_vad.onnx")!, bytes: 643_854,
             sha256: "9e2449e1087496d8d4caba907f23e0bd3f78d91fa552479bb9c23ac09cbb1fd6", unpack: .file("silero_vad.onnx")),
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

    /// True when Paths.stt was checked against this app's pins, every file is still there, and the tools and
    /// libraries the server runs still match theirs (checkTools).
    static func ready() -> Bool {
        guard let pinned = try? pinned() else { return false }
        return ready(root: Paths.stt, pinned: pinned)
    }

    static func ready(root: URL, pinned: [String: String]) -> Bool {
        guard let mark = try? String(contentsOf: root.appendingPathComponent(".checked"), encoding: .utf8),
              mark == signature(pinned),
              pinned.keys.allSatisfy({ FileManager.default.fileExists(atPath: root.appendingPathComponent($0).path) }) else { return false }
        return checkTools(root: root, pinned: pinned)
    }

    /// Deletes everything in `root` that is neither pinned nor known data: what a folder installed before only the
    /// pinned files were taken still holds (sherpa-onnx's other tools, its headers, the models' scripts and samples),
    /// or anything put there since. Run before ready(), so such a folder needn't be downloaded again.
    static func prune(root: URL, pinned: [String: String], known: Set<String> = knownData) {
        let fm = FileManager.default
        let keep = Set(pinned.keys).union(known).union([".checked"])
        guard let walk = fm.enumerator(atPath: root.path) else { return }
        var folders: [String] = []
        while let relative = walk.nextObject() as? String {
            let type = (try? fm.attributesOfItem(atPath: root.appendingPathComponent(relative).path)[.type]) as? FileAttributeType
            if type == .typeDirectory { folders.append(relative) } else if !keep.contains(relative) { try? fm.removeItem(at: root.appendingPathComponent(relative)) }
        }
        // Folders left empty, deepest first.
        for folder in folders.sorted(by: { $0.count > $1.count }) where (try? fm.contentsOfDirectory(atPath: root.appendingPathComponent(folder).path))?.isEmpty == true {
            try? fm.removeItem(at: root.appendingPathComponent(folder))
        }
    }

    /// Files kept besides the pinned ones, as they come: the models' READMEs and licence. Never run or loaded.
    static let knownData: Set<String> = [
        "sherpa-onnx-nemo-parakeet-tdt-0.6b-v3-int8/README.md",
        "sherpa-onnx-pyannote-segmentation-3-0/README.md",
        "sherpa-onnx-pyannote-segmentation-3-0/LICENSE",
    ]

    /// What the server runs, or what what it runs loads: ffmpeg and ffprobe, sherpa-onnx's tools and their libraries.
    static func isRunnable(_ path: String) -> Bool {
        path.hasPrefix("ffmpeg/") || path.hasPrefix("sherpa/bin/") || path.hasPrefix("sherpa/lib/")
    }

    /// Downloads, unpacks and checks everything into a fresh folder, then swaps it in. `progress` gets a line of text
    /// and a fraction (0...1) as it goes.
    static func install(progress: @escaping @MainActor (String, Double) -> Void) async throws {
        try await install(items: items, pinned: try pinned(), known: knownData, support: Paths.support, destination: Paths.stt,
                          fetch: { try await Downloader.fetch($0, progress: $1) }, progress: progress)
    }

    /// Fetches one URL to a temporary file of its own, reporting bytes done and expected.
    typealias Fetch = @Sendable (URL, @escaping @Sendable (Int64, Int64) async -> Void) async throws -> URL

    /// The install itself, from `items` into `destination` (both folders under `support`), checked against `pinned`
    /// and keeping the `known` data files too.
    static func install(items: [Item], pinned: [String: String], known: Set<String>, support: URL, destination: URL,
                        fetch: Fetch, progress: @escaping @MainActor (String, Double) -> Void) async throws {
        let fm = FileManager.default
        try fm.createDirectory(at: support, withIntermediateDirectories: true)
        let staging = support.appendingPathComponent("stt.partial", isDirectory: true)
        let unpacking = support.appendingPathComponent("stt.unpacking", isDirectory: true)
        for folder in [staging, unpacking] {
            try? fm.removeItem(at: folder)
            try fm.createDirectory(at: folder, withIntermediateDirectories: true)
        }
        defer {
            try? fm.removeItem(at: staging)
            try? fm.removeItem(at: unpacking)
        }
        let wanted = Set(pinned.keys).union(known)
        for (n, item) in items.enumerated() {
            let step = "\(item.title) — \(n + 1) of \(items.count)"
            let file = try await fetch(item.url) { done, total in
                let part = total > 0 ? Double(done) / Double(total) : 0
                let mb = { (b: Int64) in String(format: "%.0f MB", Double(b) / 1_048_576) }
                await progress("\(step): \(mb(done))\(total > 0 ? " of \(mb(total))" : "")", (Double(n) + part) / Double(items.count))
            }
            defer { try? fm.removeItem(at: file) }
            guard try hash(file) == item.sha256 else {
                throw Failure(message: "\(item.title) didn't match its pinned hash, so it was thrown away. Try again later.")
            }
            // A fresh folder for each download: nothing one archive carries can land among another's files.
            let folder = unpacking.appendingPathComponent("\(n)", isDirectory: true)
            try fm.createDirectory(at: folder, withIntermediateDirectories: false)
            try unpack(file, item.unpack, into: folder)
            try take(from: folder, item.unpack, wanted: wanted, into: staging)
        }

        await progress("Checking every file…", 1)
        for (path, want) in pinned {
            let url = staging.appendingPathComponent(path)
            guard fm.fileExists(atPath: url.path) else { throw Failure(message: "\(path) is missing from the download.") }
            guard try hash(url) == want else { throw Failure(message: "\(path) didn't match its pinned hash, so nothing was installed.") }
        }
        // The tools the server runs are executable whatever the archive said; everything else is plain data.
        for path in wanted where fm.fileExists(atPath: staging.appendingPathComponent(path).path) {
            let tool = path.hasPrefix("ffmpeg/") || path.hasPrefix("sherpa/bin/")
            try fm.setAttributes([.posixPermissions: tool ? 0o755 : 0o644], ofItemAtPath: staging.appendingPathComponent(path).path)
        }
        // sherpa-onnx's tools and libraries are signed ad hoc. They run only because they carry no quarantine flag:
        // with one, Gatekeeper would block them the first time the server runs them. URLSession, tar and ditto set
        // none today; any flag a later download path adds is cleared here, only after every hash has matched. They run
        // as the server's child processes, never loaded into it (it has its own copies), so its signature never covers them.
        try clearQuarantine(staging)
        try signature(pinned).write(to: staging.appendingPathComponent(".checked"), atomically: true, encoding: .utf8)
        try? fm.removeItem(at: destination)
        try fm.moveItem(at: staging, to: destination)
    }

    /// Unpacks one download into its own empty folder.
    private static func unpack(_ file: URL, _ unpack: Item.Unpack, into folder: URL) throws {
        switch unpack {
        case .tarBz2:
            try run("/usr/bin/tar", ["-xjf", file.path, "-C", folder.path])
        case .zip:
            try run("/usr/bin/ditto", ["-x", "-k", file.path, folder.path])
        case .file(let name):
            try FileManager.default.moveItem(at: file, to: folder.appendingPathComponent(name))
        }
    }

    /// Where a file unpacked at `path` belongs in stt, or nil when it lies outside what the download is for.
    static func destination(_ path: String, _ unpack: Item.Unpack) -> String? {
        switch unpack {
        case .tarBz2(let rename?):
            path.hasPrefix(rename.from + "/") ? rename.to + path.dropFirst(rename.from.count) : nil
        case .tarBz2(nil), .file:
            path
        case .zip(let folder):
            "\(folder)/\(path)"
        }
    }

    /// Moves the wanted files of an unpacked download into the staging folder; the rest stays behind and is
    /// deleted with it. A wanted file must be a plain file (not a link), and come from one download only.
    private static func take(from folder: URL, _ unpack: Item.Unpack, wanted: Set<String>, into staging: URL) throws {
        let fm = FileManager.default
        guard let walk = fm.enumerator(atPath: folder.path) else { return }
        var found: [(from: URL, to: String)] = []
        while let relative = walk.nextObject() as? String {
            guard let dest = destination(relative, unpack), wanted.contains(dest) else { continue }
            let from = folder.appendingPathComponent(relative)
            guard (try? fm.attributesOfItem(atPath: from.path)[.type] as? FileAttributeType) == .typeRegular else {
                throw Failure(message: "\(dest) in the download isn't a plain file, so nothing was installed.")
            }
            found.append((from, dest))
        }
        for (from, dest) in found {
            let to = staging.appendingPathComponent(dest)
            guard !fm.fileExists(atPath: to.path) else { throw Failure(message: "\(dest) came in two downloads, so nothing was installed.") }
            try fm.createDirectory(at: to.deletingLastPathComponent(), withIntermediateDirectories: true)
            try fm.moveItem(at: from, to: to)
        }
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

    /// Whether the tools and libraries the server runs (isRunnable) still match their pins, and nothing else sits
    /// beside them: sherpa-onnx's tools look for libraries next to themselves first (@loader_path), so an extra one
    /// there would be loaded. Each file is hashed again unless it is, by its inode, size, and modification and change
    /// times, the very file this process last hashed: a cheap check on every ready(), and a full one on any change.
    static func checkTools(root: URL, pinned: [String: String]) -> Bool {
        let tools = pinned.filter { isRunnable($0.key) }
        let folders = Set(tools.keys.map { ($0 as NSString).deletingLastPathComponent })
        for folder in folders {
            guard let names = try? FileManager.default.contentsOfDirectory(atPath: root.appendingPathComponent(folder).path),
                  names.allSatisfy({ tools["\(folder)/\($0)"] != nil }) else { return false }
        }
        return tools.allSatisfy { path, want in
            let url = root.appendingPathComponent(path)
            var st = stat()
            guard lstat(url.path, &st) == 0, st.st_mode & S_IFMT == S_IFREG else { return false }
            let stamp = "\(st.st_dev):\(st.st_ino):\(st.st_size):\(st.st_mtimespec.tv_sec).\(st.st_mtimespec.tv_nsec):\(st.st_ctimespec.tv_sec).\(st.st_ctimespec.tv_nsec) \(want)"
            if hashed.get(url.path) == stamp { return true }
            guard (try? hash(url)) == want else { return false }
            hashed.set(url.path, stamp)
            return true
        }
    }

    /// Files this process hashed and found matching, by path: their stat stamp and pin then.
    private static let hashed = Stamps()

    private final class Stamps: @unchecked Sendable {
        private let lock = NSLock()
        private var stamps: [String: String] = [:]
        func get(_ path: String) -> String? { lock.withLock { stamps[path] } }
        func set(_ path: String, _ stamp: String) { lock.withLock { stamps[path] = stamp } }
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
