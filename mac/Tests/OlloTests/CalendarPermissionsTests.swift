import Foundation
import Testing

/// Without its purpose string macOS ends the app when it asks for calendars or reminders, and without the
/// entitlement the hardened runtime refuses them: both are in what build.sh copies into Ollo.app.
@Suite struct CalendarPermissionsTests {
    let resources = URL(fileURLWithPath: #filePath).deletingLastPathComponent().appendingPathComponent("../../Resources")

    @Test func theInfoPlistSaysWhy() throws {
        let info = try #require(NSDictionary(contentsOf: resources.appendingPathComponent("Info.plist")) as? [String: Any])
        #expect((info["NSCalendarsFullAccessUsageDescription"] as? String)?.isEmpty == false)
        #expect((info["NSRemindersFullAccessUsageDescription"] as? String)?.isEmpty == false)
    }

    @Test func theAppIsEntitledToEventKit() throws {
        let entitlements = try #require(NSDictionary(contentsOf: resources.appendingPathComponent("Ollo.entitlements")) as? [String: Any])
        #expect(entitlements["com.apple.security.personal-information.calendars"] as? Bool == true)
    }
}
