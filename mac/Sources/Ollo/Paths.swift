import Foundation

/// Where the app keeps what it needs to run Ollo on this Mac.
///   ~/Library/Application Support/Ollo/data   the meetings (meetings.db, transcripts): Ollo:DataRoot, kept out of Spotlight
///   ~/Library/Application Support/Ollo/stt    the speech tools and models, downloaded once (SpeechTools)
///   ~/Library/Logs/Ollo                        server.log, sync.log and app.log
enum Paths {
    static let support = FileManager.default.urls(for: .applicationSupportDirectory, in: .userDomainMask)[0]
        .appendingPathComponent(Flavor.supportFolder, isDirectory: true)
    static let data = support.appendingPathComponent("data", isDirectory: true)
    static let stt = support.appendingPathComponent("stt", isDirectory: true)
    static let serverPid = support.appendingPathComponent("server.pid")
    static let logs = FileManager.default.homeDirectoryForCurrentUser.appendingPathComponent(Flavor.logsFolder, isDirectory: true)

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


#if OLLO_QA
/// The QA build ("Ollo QA", net.traxsharp.ollo.qa): `bash mac/build.sh --qa`, from ops/qa/mac-up.sh. Compiled only with
/// -DOLLO_QA, which a release never has. It keeps out of the real app's way: what it keeps is under root (and its logs
/// in ~/Library/Logs/Ollo QA), with its own defaults, Keychain service, TCC grants and URL scheme, no updates, no global
/// shortcuts, and never the sync LaunchAgent. Calendar and Reminders are fakes: JSON files in root, never EventKit.
enum QA {
    static let name = "Ollo QA"
    /// ~/Library/Application Support/Ollo QA: the meetings (data), the speech tools (stt), the fake calendar.
    static let root = FileManager.default.urls(for: .applicationSupportDirectory, in: .userDomainMask)[0]
        .appendingPathComponent(name, isDirectory: true)
    /// Stands in for the home folder: the notes and inbox are home/Ollo/…, and the server and sync job run with it as
    /// HOME, so the QA build never reads or writes the real ~/Ollo (nor finds the real sync LaunchAgent).
    static let home = root.appendingPathComponent("home", isDirectory: true)
    /// What the fake calendar holds (ops/qa/mac-up.sh writes it from ops/qa/calendar.json, with real times).
    static let calendarFile = root.appendingPathComponent("calendar.json")
    /// What "Apple Reminders" received: one entry per item, appended.
    static let remindersFile = root.appendingPathComponent("reminders.json")
}

/// The QA build's values (see the real ones below).
enum Flavor {
    static var name: String { QA.name }
    static var supportFolder: String { QA.name }
    static var logsFolder: String { "Library/Logs/Ollo QA" }
    static var home: URL { QA.home }
    static var syncLabel: String { "net.traxsharp.ollo.qa.sync" }
    static var scheme: String { "ollo-qa" }
    static var shortcuts: Bool { false }
    static var updates: Bool { false }
    static var fakeCalendar: Bool { true }
    static func fakeCalendars() -> [(id: String, title: String, account: String)] { QAFakeCalendar.calendars() }
    @MainActor static func fakeEvents(_ calendar: MeetingCalendar, from: Date, to: Date) -> [CalendarEvent] {
        calendar.on ? QAFakeCalendar.events(from: from, to: to, off: calendar.off) : []
    }
    static func addReminders(_ request: RemindersRequest) throws -> Int {
        do { return try QAFakeCalendar.addReminders(request) } catch {
            throw MeetingCalendar.RemindersFailure(message: "QA: couldn't write \(QA.remindersFile.path): \(error.localizedDescription)")
        }
    }
}
#else
/// What the QA build (ops/qa, -DOLLO_QA) does differently, as the real app's values. Each stands in place for the
/// literal it replaced, so this build compiles to the same bytes as without the QA build: keep it that way (no lines
/// added above code, which would move the line numbers compiled into it).
enum Flavor {
    static var name: String { "Ollo" }                 // the window's title, the Keychain items' service
    static var supportFolder: String { "Ollo" }        // ~/Library/Application Support/<this>
    static var logsFolder: String { "Library/Logs/Ollo" }
    static var home: URL { FileManager.default.homeDirectoryForCurrentUser } // ~/Ollo's parent, the server's and sync's HOME
    static var syncLabel: String { "net.traxsharp.ollo.sync" }
    static var scheme: String { "ollo" }               // ollo:// links
    static var shortcuts: Bool { true }                // global shortcuts
    static var updates: Bool { true }                  // Sparkle
    static var fakeCalendar: Bool { false }            // EventKit
    static func fakeCalendars() -> [(id: String, title: String, account: String)] { [] }
    @MainActor static func fakeEvents(_ calendar: MeetingCalendar, from: Date, to: Date) -> [CalendarEvent] { [] }
    static func addReminders(_ request: RemindersRequest) throws -> Int { 0 }
}
#endif
