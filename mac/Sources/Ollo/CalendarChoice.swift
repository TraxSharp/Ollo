import Foundation

/// A calendar event as Ollo looks at it: what EventKit says about it, without EventKit (MeetingCalendar fills it in),
/// so choosing one can be tested.
struct CalendarEvent: Equatable {
    struct Attendee: Equatable, Encodable {
        let name: String
        let email: String
    }

    var id: String
    var title: String
    var start: Date
    var end: Date
    var allDay = false
    /// You said no to it.
    var declined = false
    /// The people invited, without rooms and other resources. Yours is among them on an invitation.
    var attendees: [Attendee] = []
    /// Whether someone other than you is invited.
    var withOthers = false
    var calendar = ""
    var location: String?
    /// The same for every occurrence of a repeating event; nil for a one-off.
    var seriesId: String?
}

/// Which event a recording belongs to, and which ones to remind about.
enum CalendarChoice {
    /// How long before its start an event counts as the one about to begin.
    static let soon: TimeInterval = 5 * 60
    /// How long before its start the reminder to record comes.
    static let reminderLead: TimeInterval = 60

    /// The event happening now, or starting within five minutes: never an all-day or declined one. Events with other
    /// people come first; then the one whose start is nearest now (the one just started, or about to).
    static func now(_ events: [CalendarEvent], at now: Date) -> CalendarEvent? {
        events
            .filter { !$0.allDay && !$0.declined && $0.end > now && $0.start <= now.addingTimeInterval(soon) }
            .min { a, b in
                if a.withOthers != b.withOthers { return a.withOthers }
                return abs(a.start.timeIntervalSince(now)) < abs(b.start.timeIntervalSince(now))
            }
    }

    /// How long after its start an event still counts as the next one (the page's Home: "started 4 minutes ago").
    static let nextStarted: TimeInterval = 10 * 60
    /// How far ahead the next event is looked for.
    static let nextAhead: TimeInterval = 12 * 3600

    /// The next event, for the page's Home: never an all-day or declined one. One still going that started at most
    /// ten minutes ago, or one starting within twelve hours; the earliest start wins, and at the same start the one
    /// with other people.
    static func next(_ events: [CalendarEvent], at now: Date) -> CalendarEvent? {
        events
            .filter {
                !$0.allDay && !$0.declined && $0.end > now
                    && $0.start >= now.addingTimeInterval(-nextStarted) && $0.start <= now.addingTimeInterval(nextAhead)
            }
            .min { a, b in
                if a.start != b.start { return a.start < b.start }
                return a.withOthers && !b.withOthers
            }
    }

    /// The events to remind about now: with other people, neither all-day nor declined, starting within a minute,
    /// and not reminded about already (`reminded` holds reminderKey).
    static func reminders(_ events: [CalendarEvent], at now: Date, reminded: Set<String>) -> [CalendarEvent] {
        events.filter {
            $0.withOthers && !$0.allDay && !$0.declined && $0.start > now
                && $0.start.timeIntervalSince(now) <= reminderLead && !reminded.contains(reminderKey($0))
        }
    }

    /// One occurrence of an event: a moved meeting is reminded about again.
    static func reminderKey(_ event: CalendarEvent) -> String {
        "\(event.id)@\(Int(event.start.timeIntervalSince1970))"
    }

    /// The most the page is given, whatever the calendar holds.
    static let maxAttendees = 100
    static let maxText = 500

    /// What the page gets (window.olloCalendarNow and olloCalendarNext): the event, or null.
    static func json(_ event: CalendarEvent?) -> String {
        guard let event else { return "null" }
        struct Page: Encodable {
            let title: String
            let start: String
            let end: String
            let attendees: [CalendarEvent.Attendee]
            let calendar: String
            let location: String?
            let seriesId: String?
        }
        let iso = ISO8601DateFormatter()
        let cut = { (s: String) in String(s.prefix(maxText)) }
        let page = Page(title: cut(event.title), start: iso.string(from: event.start), end: iso.string(from: event.end),
                        attendees: event.attendees.prefix(maxAttendees).map { .init(name: cut($0.name), email: cut($0.email)) },
                        calendar: cut(event.calendar), location: event.location.map(cut), seriesId: event.seriesId.map(cut))
        let encoder = JSONEncoder()
        encoder.outputFormatting = .withoutEscapingSlashes
        return String(data: try! encoder.encode(page), encoding: .utf8)!
    }
}
