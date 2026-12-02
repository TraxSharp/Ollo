import Foundation
import Testing
@testable import Ollo

/// ollo:// links that record, mute or sync ask first, whatever app is in front: any web page or app can open a
/// link. Shortcuts and the menus never go through this.
@MainActor @Suite struct LinkCommandTests {
    @Test func recordMuteAndSyncFromALinkAlwaysAsk() {
        for command in [Command.record, .mute, .sync] {
            #expect(AppDelegate.linkNeedsConfirmation(command))
        }
    }

    @Test func otherCommandsNeverAsk() {
        for command in [Command.open, .note, .search, .ask, .panel] {
            #expect(!AppDelegate.linkNeedsConfirmation(command))
        }
    }
}
