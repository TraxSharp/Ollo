import Foundation

/// Where the app keeps what it needs to run Ollo on this Mac.
///   ~/Library/Application Support/Ollo/data   the meetings (meetings.db, transcripts): Ollo:DataRoot, kept out of Spotlight
///   ~/Library/Application Support/Ollo/stt    the speech tools and models, downloaded once (SpeechTools)
///   ~/Library/Logs/Ollo                        server.log, sync.log and app.log
enum Paths {
    static let support = FileManager.default.urls(for: .applicationSupportDirectory, in: .userDomainMask)[0]
        .appendingPathComponent("Ollo", isDirectory: true)
    static let data = support.appendingPathComponent("data", isDirectory: true)
    static let stt = support.appendingPathComponent("stt", isDirectory: true)
    static let serverPid = support.appendingPathComponent("server.pid")
    static let logs = FileManager.default.homeDirectoryForCurrentUser.appendingPathComponent("Library/Logs/Ollo", isDirectory: true)

    /// Makes the meetings folder, marked so Spotlight never indexes it (.metadata_never_index): transcripts and
    /// summaries stay out of search and its index. The notes folder is the person's vault and stays searchable.
    static func prepareData(_ folder: URL = data) throws {
        let fm = FileManager.default
        try fm.createDirectory(at: folder, withIntermediateDirectories: true)
        let marker = folder.appendingPathComponent(".metadata_never_index")
        if !fm.fileExists(atPath: marker.path) { try Data().write(to: marker) }
    }

    /// The server, inside the app (mac/build-server.sh puts it there).
    static var server: URL { Bundle.main.resourceURL!.appendingPathComponent("server", isDirectory: true) }

    /// A log file to append to, started afresh once it passes 10 MB (the old one is kept as .1).
    static func log(_ name: String) -> FileHandle? {
        try? FileManager.default.createDirectory(at: logs, withIntermediateDirectories: true)
        let file = logs.appendingPathComponent(name)
        let fm = FileManager.default
        if let size = try? fm.attributesOfItem(atPath: file.path)[.size] as? Int, size > 10_000_000 {
            let old = logs.appendingPathComponent(name + ".1")
            try? fm.removeItem(at: old)
            try? fm.moveItem(at: file, to: old)
        }
        if !fm.fileExists(atPath: file.path) { fm.createFile(atPath: file.path, contents: nil) }
        let handle = try? FileHandle(forWritingTo: file)
        _ = try? handle?.seekToEnd()
        return handle
    }

    /// One line in the app's own log (app.log), with the time: something the app changed by itself.
    static func note(_ line: String) {
        guard let handle = log("app.log") else { return }
        defer { try? handle.close() }
        try? handle.write(contentsOf: Data("\(ISO8601DateFormatter().string(from: Date())) \(line)\n".utf8))
    }

    /// The last lines of a log, for an error page.
    static func tail(_ name: String, lines: Int = 30) -> String {
        guard let text = try? String(contentsOf: logs.appendingPathComponent(name), encoding: .utf8) else { return "" }
        return text.split(separator: "\n", omittingEmptySubsequences: false).suffix(lines).joined(separator: "\n")
    }
}
