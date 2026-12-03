import Foundation
import Testing
@testable import Ollo

/// Which calendar event a recording is of, and which ones get a reminder to record.
@Suite struct CalendarChoiceTests {
    let now = Date(timeIntervalSince1970: 1_800_000_000)

    func event(_ id: String, from: TimeInterval, minutes: TimeInterval = 30, others: Bool = true,
               allDay: Bool = false, declined: Bool = false) -> CalendarEvent {
        CalendarEvent(id: id, title: id, start: now.addingTimeInterval(from), end: now.addingTimeInterval(from + minutes * 60),
                      allDay: allDay, declined: declined,
                      attendees: others ? [.init(name: "Dana", email: "dana@example.com")] : [], withOthers: others)
    }

    @Test func theOneHappeningNow() {
        #expect(CalendarChoice.now([event("a", from: -600)], at: now)?.id == "a")
    }

    @Test func oneStartingWithinFiveMinutes() {
        #expect(CalendarChoice.now([event("soon", from: 240)], at: now)?.id == "soon")
        #expect(CalendarChoice.now([event("later", from: 360)], at: now) == nil)
    }

    @Test func nothingThatHasEnded() {
        #expect(CalendarChoice.now([event("done", from: -3600, minutes: 30)], at: now) == nil)
    }

    @Test func theJustStartedOneBeatsALongBlock() {
        let block = event("block", from: -3600, minutes: 180)
        let standup = event("standup", from: -60, minutes: 15)
        #expect(CalendarChoice.now([block, standup], at: now)?.id == "standup")
        // The next meeting about to start beats the one ending.
        let ending = event("ending", from: -1680, minutes: 30)
        let next = event("next", from: 120)
        #expect(CalendarChoice.now([ending, next], at: now)?.id == "next")
    }

    @Test func declinedAndAllDayAreSkipped() {
        let events = [event("declined", from: -60, declined: true), event("holiday", from: -3600, minutes: 1440, allDay: true)]
        #expect(CalendarChoice.now(events, at: now) == nil)
        #expect(CalendarChoice.now(events + [event("real", from: -300)], at: now)?.id == "real")
    }

    @Test func eventsWithOtherPeopleComeFirst() {
        let focus = event("focus", from: -60, others: false)
        let call = event("call", from: -900, others: true)
        #expect(CalendarChoice.now([focus, call], at: now)?.id == "call")
        // With nobody else in any of them, the one alone still counts.
        #expect(CalendarChoice.now([focus], at: now)?.id == "focus")
    }

    // MARK: The next event (the page's Home)

    @Test func nextSkipsAllDayAndDeclined() {
        let events = [event("declined", from: 600, declined: true), event("holiday", from: -3600, minutes: 1440, allDay: true)]
        #expect(CalendarChoice.next(events, at: now) == nil)
        #expect(CalendarChoice.next(events + [event("real", from: 3600)], at: now)?.id == "real")
    }

    @Test func nextIsTheEarliest() {
        let later = event("later", from: 7200)
        let sooner = event("sooner", from: 240)
        #expect(CalendarChoice.next([later, sooner], at: now)?.id == "sooner")
    }

    @Test func nextCountsOneStartedUpToTenMinutesAgo() {
        #expect(CalendarChoice.next([event("started", from: -300)], at: now)?.id == "started")
        #expect(CalendarChoice.next([event("long", from: -1200, minutes: 60)], at: now) == nil)
        // The one started five minutes ago comes before the one in an hour.
        #expect(CalendarChoice.next([event("hour", from: 3600), event("started", from: -300)], at: now)?.id == "started")
    }

    @Test func nextLooksTwelveHoursAhead() {
        #expect(CalendarChoice.next([event("evening", from: 11 * 3600)], at: now)?.id == "evening")
        #expect(CalendarChoice.next([event("tomorrow", from: 13 * 3600)], at: now) == nil)
    }

    @Test func nextAtTheSameStartPrefersOneWithOthers() {
        let alone = event("alone", from: 900, others: false)
        let call = event("call", from: 900, others: true)
        #expect(CalendarChoice.next([alone, call], at: now)?.id == "call")
        #expect(CalendarChoice.next([call, alone], at: now)?.id == "call")
    }

    @Test func remindsAMinuteBeforeAMeetingWithOthersOnce() {
        let call = event("call", from: 50)
        let alone = event("alone", from: 50, others: false)
        let far = event("far", from: 300)
        let started = event("started", from: -5)
        let declined = event("declined", from: 30, declined: true)
        let allDay = event("allday", from: 30, allDay: true)
        let due = CalendarChoice.reminders([call, alone, far, started, declined, allDay], at: now, reminded: [])
        #expect(due.map(\.id) == ["call"])
        #expect(CalendarChoice.reminders([call], at: now, reminded: [CalendarChoice.reminderKey(call)]).isEmpty)
        // Moved to another time, it's a new reminder.
        var moved = call
        moved.start = now.addingTimeInterval(40)
        #expect(CalendarChoice.reminders([moved], at: now, reminded: [CalendarChoice.reminderKey(call)]).count == 1)
    }

    @MainActor @Test func theReminderSaysWhenAndAsks() {
        let text = RecordReminder.text(event("Design review", from: 60))
        #expect(text.hasPrefix("Design review starts at "))
        #expect(text.hasSuffix(". Record?"))
    }

    @Test func thePageGetsTheEventOrNull() throws {
        #expect(CalendarChoice.json(nil) == "null")
        var e = event("Weekly sync", from: -60)
        e.calendar = "Work"
        e.seriesId = "series-1"
        let json = try #require(JSONSerialization.jsonObject(with: Data(CalendarChoice.json(e).utf8)) as? [String: Any])
        #expect(json["title"] as? String == "Weekly sync")
        #expect(json["calendar"] as? String == "Work")
        #expect(json["seriesId"] as? String == "series-1")
        #expect(json["location"] == nil)
        #expect((json["start"] as? String)?.hasSuffix("Z") == true)
        let people = try #require(json["attendees"] as? [[String: String]])
        #expect(people == [["name": "Dana", "email": "dana@example.com"]])
    }

    @Test func thePageGetsAtMostAHundredPeopleAndShortText() throws {
        var e = event(String(repeating: "x", count: 2000), from: 0)
        e.attendees = (0..<300).map { .init(name: "P\($0)", email: "p\($0)@example.com") }
        let json = try #require(JSONSerialization.jsonObject(with: Data(CalendarChoice.json(e).utf8)) as? [String: Any])
        #expect((json["attendees"] as? [Any])?.count == 100)
        #expect((json["title"] as? String)?.count == 500)
    }
}
