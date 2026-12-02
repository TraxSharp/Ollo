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

    var eventAccess: EKAuthorizationStatus { EKEventStore.authorizationStatus(for: .event) }
    var hasEventAccess: Bool { eventAccess == .fullAccess }

    /// Asks macOS for the calendars (the first time it shows its own prompt); true once allowed.
    func requestEvents() async -> Bool {
        if hasEventAccess { return true }
        let granted = await withCheckedContinuation { (done: CheckedContinuation<Bool, Never>) in
            store.requestFullAccessToEvents { granted, _ in done.resume(returning: granted) }
        }
        if granted { store.reset() }
        return granted
    }

    /// Asks macOS for Reminders, the first time the page sends something there.
    func requestReminders() async -> Bool {
        if EKEventStore.authorizationStatus(for: .reminder) == .fullAccess { return true }
        let granted = await withCheckedContinuation { (done: CheckedContinuation<Bool, Never>) in
            store.requestFullAccessToReminders { granted, _ in done.resume(returning: granted) }
        }
        if granted { store.reset() }
        return granted
    }

    // MARK: Events

    /// Every calendar on this Mac, for Settings: id, title and its account.
    func calendars() -> [(id: String, title: String, account: String)] {
        guard hasEventAccess else { return [] }
        return store.calendars(for: .event)
            .map { ($0.calendarIdentifier, $0.title, $0.source?.title ?? "") }
            .sorted { ($0.account, $0.title) < ($1.account, $1.title) }
    }

    /// The events of the counted calendars overlapping from `from` to `to`; none while off or without access.
    func events(from: Date, to: Date) -> [CalendarEvent] {
        guard on, hasEventAccess else { return [] }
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
        guard await requestReminders() else {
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
