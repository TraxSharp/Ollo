import Foundation
import Testing
@testable import Ollo

/// What the page posts to the app (window.webkit.messageHandlers.ollo).
@MainActor @Suite struct PageMessageTests {
    @Test func aSyncTheServerHasRecorded() {
        #expect(PageMessage(["syncRequested": true]) == .syncRequested)
        #expect(PageMessage(["syncRequested": false]) == nil)
    }

    @Test func theOthers() {
        #expect(PageMessage(["recording": true, "muted": false]) == .recording(true, muted: false))
        #expect(PageMessage(["action": "settings.notes"]) == .action(.settingsNotes))
        #expect(PageMessage(["systemAudio": "start"]) == .systemAudio(start: true))
        let at = "2026-11-30T10:00:00.123Z"
        guard case .vault(let info) = PageMessage(["vault": ["state": "Synced", "autoSync": true, "syncedAt": at]]) else {
            Issue.record("not a vault message")
            return
        }
        #expect(info.state == "Synced" && info.autoSync && info.syncedAt != nil)
    }

    @Test func theNextCalendarEvent() {
        #expect(PageMessage(["calendarNext": true]) == .calendarNext)
        #expect(PageMessage(["calendarNext": false]) == nil)
        #expect(PageMessage(["calendarNext": 1]) == nil)
        #expect(PageMessage(["calendarNext": "yes"]) == nil)
        #expect(PageMessage(["calendarNext": true, "calendarNow": true]) == nil)
        #expect(PageMessage(["calendarNext": true, "recording": true]) == nil)
    }

    @Test func settingsTabsThePageOpens() {
        #expect(PageMessage(["action": "settings.calendar"]) == .action(.settingsCalendar))
        #expect(PageMessage(["action": "settings.shortcuts"]) == .action(.settingsShortcuts))
        #expect(PageAction.settingsCalendar.rawValue == "settings.calendar")
        #expect(PageAction.settingsShortcuts.rawValue == "settings.shortcuts")
        #expect(PageMessage(["action": "settings.nowhere"]) == nil)
    }

    @Test func anythingElseIsIgnored() {
        #expect(PageMessage(["action": "rm -rf"]) == nil)
        #expect(PageMessage([:]) == nil)
    }
}
