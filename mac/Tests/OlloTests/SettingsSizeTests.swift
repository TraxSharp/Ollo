import AppKit
import Testing
@testable import Ollo

/// The Settings window's size for a page: the page's own height, up to the screen's, and never narrower than the pages.
@Suite struct SettingsSizeTests {
    @Test func aPageFitsWhole() {
        #expect(SettingsSize.content(fitting: NSSize(width: 500, height: 640.4), minWidth: 648, maxHeight: 900) == NSSize(width: 648, height: 641))
    }

    @Test func aPageTallerThanTheScreenScrolls() {
        #expect(SettingsSize.content(fitting: NSSize(width: 648, height: 1400), minWidth: 648, maxHeight: 780).height == 780)
    }

    @Test func theScreenLeavesRoomForTheTitleAndToolbar() {
        #expect(SettingsSize.maxHeight(screen: 900) == 780)
        #expect(SettingsSize.maxHeight(screen: 300) == 360)
        #expect(SettingsSize.maxHeight(screen: nil) == 780)
    }
}
