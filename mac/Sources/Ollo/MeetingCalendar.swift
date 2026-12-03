import AppKit
import EventKit

/// The calendars on this Mac (whatever accounts macOS has: iCloud, Google, Exchange), read with EventKit and never
/// sent anywhere. Off until it's turned on in Settings → Calendar; only then does macOS ask for access. Also adds the
/// page's action items to Apple Reminders, asking for that access the first time.
///   defaults write net.traxsharp.ollo CalendarOn -bool true
///   defaults write net.traxsharp.ollo CalendarRemind -bool true
///   defaults write net.traxsharp.ollo CalendarsOff -array <calendar id>…   (calendars that don't count)
@MainActor
final class MeetingCalendar {
    static let shared = MeetingCalendar()
    private let store = EKEventStore()
    private var defaults: UserDefaults { .standard }

    // MARK: Settings

    var on: Bool {
        get { defaults.bool(forKey: "CalendarOn") }
        set { defaults.set(newValue, forKey: "CalendarOn") }
    }

    var remind: Bool {
        get { defaults.bool(forKey: "CalendarRemind") }
        set { defaults.set(newValue, forKey: "CalendarRemind") }
    }

    /// Calendars left out, by identifier; a calendar added later counts until it's unticked.
    var off: Set<String> {
        get { Set(defaults.stringArray(forKey: "CalendarsOff") ?? []) }
        set { defaults.set(newValue.sorted(), forKey: "CalendarsOff") }
    }

    // MARK: Access

    var eventAccess: EKAuthorizationStatus { Flavor.fakeCalendar ? .fullAccess : EKEventStore.authorizationStatus(for: .event) }
    var hasEventAccess: Bool { eventAccess == .fullAccess }

    /// Asks macOS for the calendars (the first time it shows its own prompt); true once allowed.
    func requestEvents() async -> Bool {
        if hasEventAccess { return true }
        let granted = await withCheckedContinuation { (done: CheckedContinuation<Bool, Never>) in
            // @Sendable: EventKit answers on its own queue, and a closure written here would otherwise be the main
            // actor's, which Swift checks when it's called: the first answer crashed the app.
            store.requestFullAccessToEvents { @Sendable granted, _ in done.resume(returning: granted) }
        }
        if granted { store.reset() }
        return granted
    }

    /// Asks macOS for Reminders, the first time the page sends something there.
    func requestReminders() async -> Bool {
        if Flavor.fakeCalendar || EKEventStore.authorizationStatus(for: .reminder) == .fullAccess { return true }
        let granted = await withCheckedContinuation { (done: CheckedContinuation<Bool, Never>) in
            // @Sendable: EventKit answers on its own queue, and a closure written here would otherwise be the main
            // actor's, which Swift checks when it's called: the first answer crashed the app.
            store.requestFullAccessToReminders { @Sendable granted, _ in done.resume(returning: granted) }
        }
        if granted { store.reset() }
        return granted
    }

    // MARK: Events

    /// Every calendar on this Mac, for Settings: id, title and its account.
    func calendars() -> [(id: String, title: String, account: String)] {
        guard hasEventAccess, !Flavor.fakeCalendar else { return Flavor.fakeCalendars() }
        return store.calendars(for: .event)
            .map { ($0.calendarIdentifier, $0.title, $0.source?.title ?? "") }
            .sorted { ($0.account, $0.title) < ($1.account, $1.title) }
    }

    /// The events of the counted calendars overlapping from `from` to `to`; none while off or without access.
    func events(from: Date, to: Date) -> [CalendarEvent] {
        guard on, hasEventAccess, !Flavor.fakeCalendar else { return Flavor.fakeEvents(self, from: from, to: to) }
        let skip = off
        let calendars = store.calendars(for: .event).filter { !skip.contains($0.calendarIdentifier) }
        guard !calendars.isEmpty else { return [] }
        let predicate = store.predicateForEvents(withStart: from, end: to, calendars: calendars)
        return store.events(matching: predicate).filter { $0.status != .canceled }.map(Self.event)
    }

    /// The event for a recording starting now (CalendarChoice.now), as the page's JSON: an object, or null.
    func nowJSON(at now: Date = Date()) -> String {
        let events = events(from: now.addingTimeInterval(-12 * 3600), to: now.addingTimeInterval(CalendarChoice.soon + 60))
        return CalendarChoice.json(CalendarChoice.now(events, at: now))
    }

    /// The next event, for the page's Home (CalendarChoice.next), as the page's JSON: an object, or null.
    func nextJSON(at now: Date = Date()) -> String {
        let events = events(from: now.addingTimeInterval(-3600), to: now.addingTimeInterval(CalendarChoice.nextAhead))
        return CalendarChoice.json(CalendarChoice.next(events, at: now))
    }

    private static func event(_ e: EKEvent) -> CalendarEvent {
        let people = (e.attendees ?? []).filter { $0.participantType == .person || $0.participantType == .unknown }
        let me = people.first { $0.isCurrentUser }
        let attendees = people.map { p in
            let email = p.url.absoluteString.lowercased().hasPrefix("mailto:") ? String(p.url.absoluteString.dropFirst(7)) : ""
            return CalendarEvent.Attendee(name: p.name ?? email, email: email.removingPercentEncoding ?? email)
        }
        return CalendarEvent(
            id: e.calendarItemIdentifier,
            title: e.title ?? "",
            start: e.startDate,
            end: e.endDate,
            allDay: e.isAllDay,
            declined: me?.participantStatus == .declined,
            attendees: attendees,
            withOthers: people.contains { !$0.isCurrentUser },
            calendar: e.calendar?.title ?? "",
            location: e.location.flatMap { $0.isEmpty ? nil : $0 },
            seriesId: e.hasRecurrenceRules ? e.calendarItemIdentifier : nil)
    }

    // MARK: Reminders

    struct RemindersFailure: Error {
        let message: String
    }

    /// Adds the page's items to Reminders, in the list named (if there is one by that name) or the default list.
    /// Returns how many were added.
    func addReminders(_ request: RemindersRequest) async throws -> Int {
        if Flavor.fakeCalendar { return try Flavor.addReminders(request) }; guard await requestReminders() else {
            throw RemindersFailure(message: "Ollo isn't allowed to use Reminders. Allow it in System Settings → Privacy & Security → Reminders.")
        }
        let lists = store.calendars(for: .reminder)
        guard let list = request.list.flatMap({ name in lists.first { $0.title == name } }) ?? store.defaultCalendarForNewReminders()
        else { throw RemindersFailure(message: "Reminders has no list to add to.") }
        do {
            for item in request.items {
                let reminder = EKReminder(eventStore: store)
                reminder.title = item.title
                reminder.notes = item.notes
                reminder.dueDateComponents = item.due
                reminder.calendar = list
                try store.save(reminder, commit: false)
            }
            try store.commit()
        } catch {
            // All or none: the ones saved before the failure aren't committed.
            store.reset()
            throw RemindersFailure(message: "Reminders didn't take them: \(error.localizedDescription)")
        }
        return request.items.count
    }
}

#if OLLO_QA
/// The QA build's calendar and Reminders. calendar.json is
///   { "calendars": [{ "id", "title", "account" }],
///     "events": [{ "id", "title", "calendar" (an id), "start", "end" (ISO 8601), "allDay", "declined",
///                  "attendees": [{ "name", "email", "me" }], "location", "seriesId" }] }
/// and is read afresh each time, so a new one takes effect at once. reminders.json is an array of
/// { "list", "title", "notes", "due", "addedAt" }.
enum QAFakeCalendar {
    private struct File: Decodable {
        struct Calendar: Decodable {
            let id: String
            let title: String
            let account: String?
        }

        struct Person: Decodable {
            let name: String?
            let email: String?
            let me: Bool?
        }

        struct Event: Decodable {
            let id: String
            let title: String?
            let calendar: String?
            let start: Date
            let end: Date
            let allDay: Bool?
            let declined: Bool?
            let attendees: [Person]?
            let location: String?
            let seriesId: String?
        }

        let calendars: [Calendar]
        let events: [Event]
    }

    private static func load() -> File? {
        guard let data = try? Data(contentsOf: QA.calendarFile) else { return nil }
        let decoder = JSONDecoder()
        decoder.dateDecodingStrategy = .iso8601
        do { return try decoder.decode(File.self, from: data) } catch {
            Paths.note("QA: \(QA.calendarFile.path) isn't a calendar: \(error)")
            return nil
        }
    }

    static func calendars() -> [(id: String, title: String, account: String)] {
        (load()?.calendars ?? []).map { ($0.id, $0.title, $0.account ?? "QA") }
    }

    static func events(from: Date, to: Date, off: Set<String>) -> [CalendarEvent] {
        guard let file = load() else { return [] }
        let titles = Dictionary(file.calendars.map { ($0.id, $0.title) }, uniquingKeysWith: { a, _ in a })
        return file.events
            .filter { $0.start < to && $0.end > from && !off.contains($0.calendar ?? "") }
            .map { e in
                let people = e.attendees ?? []
                return CalendarEvent(
                    id: e.id, title: e.title ?? "", start: e.start, end: e.end, allDay: e.allDay ?? false,
                    declined: e.declined ?? false,
                    attendees: people.map { .init(name: $0.name ?? $0.email ?? "", email: $0.email ?? "") },
                    withOthers: people.contains { $0.me != true },
                    calendar: titles[e.calendar ?? ""] ?? "", location: e.location, seriesId: e.seriesId)
            }
    }

    static func addReminders(_ request: RemindersRequest) throws -> Int {
        let iso = ISO8601DateFormatter()
        var all = (try? JSONSerialization.jsonObject(with: Data(contentsOf: QA.remindersFile))) as? [[String: Any]] ?? []
        for item in request.items {
            var due: Any = NSNull()
            if let d = item.due {
                due = [d.year, d.month, d.day].compactMap { $0 }.map { String(format: "%02d", $0) }.joined(separator: "-")
                    + (d.hour.map { String(format: "T%02d:%02d", $0, d.minute ?? 0) } ?? "")
            }
            all.append(["list": request.list ?? "Reminders (default)", "title": item.title, "notes": item.notes ?? NSNull(),
                        "due": due, "addedAt": iso.string(from: Date())])
        }
        try FileManager.default.createDirectory(at: QA.root, withIntermediateDirectories: true)
        try JSONSerialization.data(withJSONObject: all, options: [.prettyPrinted, .sortedKeys]).write(to: QA.remindersFile, options: .atomic)
        return request.items.count
    }
}
#endif
