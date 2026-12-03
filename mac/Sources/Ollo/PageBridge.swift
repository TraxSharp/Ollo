import Foundation

/// What the page may hand the app to share, print, or add to Reminders (web/src/appBridge.ts). Each is checked
/// strictly here: the right keys and types, nothing else, and within the limits below. Anything else is ignored.
enum Bridge {
    static let maxTitle = 300
    static let maxShareText = 200_000
    static let maxURL = 2048
    static let maxListName = 200
    static let maxReminders = 100
    static let maxReminderTitle = 1000
    static let maxReminderNotes = 10_000

    /// The body's keys are all among `allowed`.
    static func only(_ body: [String: Any], _ allowed: Set<String>) -> Bool {
        Set(body.keys).isSubset(of: allowed)
    }

    /// A JSON `true`: a boolean, not the number 1 (NSNumber bridges both).
    static func isTrue(_ value: Any?) -> Bool {
        guard let yes = value as? NSNumber, CFGetTypeID(yes) == CFBooleanGetTypeID() else { return false }
        return yes.boolValue
    }

    /// A string of at most `max` characters, or nil. An NSNumber or anything else isn't one.
    static func text(_ value: Any?, max: Int) -> String? {
        guard let s = value as? String, s.count <= max else { return nil }
        return s
    }
}

/// `{ share: { title, text, url? } }`: the share menu, with the text (and an http or https link).
struct ShareRequest: Equatable {
    let title: String
    let text: String
    let url: URL?

    init?(_ value: Any?) {
        guard let body = value as? [String: Any], Bridge.only(body, ["title", "text", "url"]),
              let title = Bridge.text(body["title"], max: Bridge.maxTitle),
              let text = Bridge.text(body["text"], max: Bridge.maxShareText), !text.isEmpty else { return nil }
        var url: URL?
        if let raw = body["url"], !(raw is NSNull) {
            guard let s = Bridge.text(raw, max: Bridge.maxURL), let u = URL(string: s),
                  ["http", "https"].contains(u.scheme?.lowercased() ?? ""), u.host?.isEmpty == false else { return nil }
            url = u
        }
        self.title = title
        self.text = text
        self.url = url
    }
}

/// `{ reminders: { list?, items: [{ title, notes?, due? }] } }`: items for Apple Reminders.
struct RemindersRequest: Equatable {
    struct Item: Equatable {
        let title: String
        let notes: String?
        /// A day (an all-day reminder), or a day and a time, in this Mac's time zone.
        let due: DateComponents?
    }

    let list: String?
    let items: [Item]

    init?(_ value: Any?) {
        guard let body = value as? [String: Any], Bridge.only(body, ["list", "items"]),
              let raw = body["items"] as? [Any], (1...Bridge.maxReminders).contains(raw.count) else { return nil }
        var list: String?
        if let l = body["list"], !(l is NSNull) {
            guard let name = Bridge.text(l, max: Bridge.maxListName)?.trimmingCharacters(in: .whitespacesAndNewlines),
                  !name.isEmpty else { return nil }
            list = name
        }
        var items: [Item] = []
        for entry in raw {
            guard let item = entry as? [String: Any], Bridge.only(item, ["title", "notes", "due"]),
                  let title = Bridge.text(item["title"], max: Bridge.maxReminderTitle)?.trimmingCharacters(in: .whitespacesAndNewlines),
                  !title.isEmpty else { return nil }
            var notes: String?
            if let n = item["notes"], !(n is NSNull) {
                guard let text = Bridge.text(n, max: Bridge.maxReminderNotes) else { return nil }
                notes = text.isEmpty ? nil : text
            }
            var due: DateComponents?
            if let d = item["due"], !(d is NSNull) {
                guard let text = Bridge.text(d, max: 40), let parsed = ReminderDue.parse(text) else { return nil }
                due = parsed
            }
            items.append(Item(title: title, notes: notes, due: due))
        }
        self.list = list
        self.items = items
    }
}

/// A due date from the page: an ISO date ("2026-12-03", a day) or date and time ("2026-12-03T14:00:00Z", with
/// milliseconds or an offset), read into this Mac's time zone.
enum ReminderDue {
    static func parse(_ text: String, timeZone: TimeZone = .current) -> DateComponents? {
        var calendar = Calendar(identifier: .gregorian)
        calendar.timeZone = timeZone
        if text.wholeMatch(of: /\d{4}-\d{2}-\d{2}/) != nil {
            let parts = text.split(separator: "-").compactMap { Int($0) }
            let wanted = DateComponents(year: parts[0], month: parts[1], day: parts[2])
            // 2026-02-30 isn't a day: it would come back as March 2nd.
            guard (1...9999).contains(parts[0]), let date = calendar.date(from: wanted),
                  calendar.dateComponents([.year, .month, .day], from: date) == wanted else { return nil }
            return wanted
        }
        guard text.contains("T"),
              let date = (try? Date(text, strategy: Date.ISO8601FormatStyle(includingFractionalSeconds: true)))
                ?? (try? Date(text, strategy: .iso8601)) else { return nil }
        return calendar.dateComponents([.year, .month, .day, .hour, .minute], from: date)
    }
}

/// Links in the page that open in another app: the browser, Mail, and the task apps the page can hand action items
/// to. Nothing else, so a link in a note can't open whatever app claims some scheme.
enum ExternalLink {
    static let schemes: Set<String> = ["http", "https", "mailto", "things", "omnifocus", "todoist"]

    static func opens(_ url: URL?) -> Bool {
        guard let scheme = url?.scheme?.lowercased() else { return false }
        return schemes.contains(scheme)
    }
}
