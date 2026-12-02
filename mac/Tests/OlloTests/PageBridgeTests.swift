import Foundation
import Testing
@testable import Ollo

/// The page's calendar, share, print and Reminders messages, checked strictly (PageBridge.swift), and the links
/// the page may open in other apps.
@MainActor @Suite struct PageBridgeTests {
    @Test func askingForTheCalendarEvent() {
        #expect(PageMessage(["calendarNow": true]) == .calendarNow)
        #expect(PageMessage(["calendarNow": false]) == nil)
        #expect(PageMessage(["calendarNow": 1]) == nil)
        #expect(PageMessage(["calendarNow": "yes"]) == nil)
        #expect(PageMessage(["calendarNow": true, "recording": true]) == nil)
    }

    @Test func share() {
        let plain = PageMessage(["share": ["title": "Weekly sync", "text": "# Summary"]])
        #expect(plain == .share(ShareRequest(["title": "Weekly sync", "text": "# Summary"])!))
        guard case .share(let linked) = PageMessage(["share": ["title": "t", "text": "x", "url": "https://example.com/a"]]) else {
            Issue.record("not a share")
            return
        }
        #expect(linked.url?.absoluteString == "https://example.com/a")
        #expect(PageMessage(["share": ["title": "t", "text": "x", "url": NSNull()]]) != nil)
    }

    @Test func aShareOutOfShapeIsIgnored() {
        #expect(PageMessage(["share": ["title": "t"]]) == nil) // no text
        #expect(PageMessage(["share": ["title": "t", "text": ""]]) == nil)
        #expect(PageMessage(["share": ["title": 5, "text": "x"]]) == nil)
        #expect(PageMessage(["share": ["title": "t", "text": "x", "extra": 1]]) == nil)
        #expect(PageMessage(["share": ["title": "t", "text": "x", "url": "file:///etc/passwd"]]) == nil)
        #expect(PageMessage(["share": ["title": "t", "text": "x", "url": "javascript:alert(1)"]]) == nil)
        #expect(PageMessage(["share": ["title": String(repeating: "t", count: 301), "text": "x"]]) == nil)
        #expect(PageMessage(["share": ["title": "t", "text": String(repeating: "x", count: 200_001)]]) == nil)
        #expect(PageMessage(["share": "text"]) == nil)
    }

    @Test func print() {
        #expect(PageMessage(["print": ["title": "Weekly sync"]]) == .print(title: "Weekly sync"))
        #expect(PageMessage(["print": ["title": 3]]) == nil)
        #expect(PageMessage(["print": ["title": "t", "copies": 9]]) == nil)
        #expect(PageMessage(["print": true]) == nil)
    }

    @Test func reminders() {
        guard case .reminders(let r) = PageMessage(["reminders": [
            "list": "Work",
            "items": [["title": "Send the deck", "notes": "From Weekly sync", "due": "2026-12-03"], ["title": "Book a room"]],
        ]]) else {
            Issue.record("not reminders")
            return
        }
        #expect(r.list == "Work")
        #expect(r.items.count == 2)
        #expect(r.items[0].due == DateComponents(year: 2026, month: 12, day: 3))
        #expect(r.items[1] == .init(title: "Book a room", notes: nil, due: nil))
        guard case .reminders(let noList) = PageMessage(["reminders": ["items": [["title": "a"]]]]) else {
            Issue.record("not reminders")
            return
        }
        #expect(noList.list == nil)
    }

    @Test func remindersOutOfShapeAreIgnored() {
        #expect(PageMessage(["reminders": ["items": []]]) == nil)
        #expect(PageMessage(["reminders": ["items": Array(repeating: ["title": "a"], count: 101)]]) == nil)
        #expect(PageMessage(["reminders": ["items": [["title": "  "]]]]) == nil)
        #expect(PageMessage(["reminders": ["items": [["title": "a", "due": "tomorrow"]]]]) == nil)
        #expect(PageMessage(["reminders": ["items": [["title": "a", "due": "2026-02-30"]]]]) == nil)
        #expect(PageMessage(["reminders": ["items": [["title": "a", "priority": 1]]]]) == nil)
        #expect(PageMessage(["reminders": ["items": [["title": "a"]], "list": ""]]) == nil)
        #expect(PageMessage(["reminders": ["items": [["title": "a"]], "account": "x"]]) == nil)
        #expect(PageMessage(["reminders": ["items": ["a"]]]) == nil)
        #expect(PageMessage(["reminders": ["items": [["title": String(repeating: "a", count: 1001)]]]]) == nil)
    }

    @Test func dueDates() {
        let utc = TimeZone(identifier: "UTC")!
        #expect(ReminderDue.parse("2026-12-03", timeZone: utc) == DateComponents(year: 2026, month: 12, day: 3))
        #expect(ReminderDue.parse("2028-02-29", timeZone: utc) != nil)
        #expect(ReminderDue.parse("2026-02-29", timeZone: utc) == nil)
        #expect(ReminderDue.parse("2026-13-01", timeZone: utc) == nil)
        #expect(ReminderDue.parse("2026-12-03T14:30:00Z", timeZone: utc) == DateComponents(year: 2026, month: 12, day: 3, hour: 14, minute: 30))
        #expect(ReminderDue.parse("2026-12-03T14:30:00.123Z", timeZone: utc) == DateComponents(year: 2026, month: 12, day: 3, hour: 14, minute: 30))
        // Read into this Mac's time zone.
        let paris = TimeZone(identifier: "Europe/Paris")!
        #expect(ReminderDue.parse("2026-12-03T14:30:00Z", timeZone: paris)?.hour == 15)
        #expect(ReminderDue.parse("2026-12-03T14:30:00+01:00", timeZone: utc)?.hour == 13)
        for bad in ["", "2026-12", "03/12/2026", "2026-12-03T", "2026-12-03 14:30", "x2026-12-03", "2026-12-03\n"] {
            #expect(ReminderDue.parse(bad, timeZone: utc) == nil, "\(bad)")
        }
    }

    @Test func linksThatOpenInOtherApps() {
        for ok in ["https://example.com", "http://example.com", "mailto:a@example.com", "things:///add?title=x",
                   "omnifocus:///add?name=x", "todoist://addtask?content=x", "HTTPS://EXAMPLE.COM"] {
            #expect(ExternalLink.opens(URL(string: ok)), "\(ok)")
        }
        for no in ["file:///Applications/Calculator.app", "javascript:alert(1)", "ollo://record", "x-apple.systempreferences:x",
                   "smb://host/share", "ssh://host", "vnc://host", "tel:123", "facetime:a@example.com", "data:text/html,x"] {
            #expect(!ExternalLink.opens(URL(string: no)), "\(no)")
        }
        #expect(!ExternalLink.opens(nil))
    }
}
