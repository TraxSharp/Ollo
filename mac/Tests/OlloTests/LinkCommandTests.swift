import Foundation
import Testing
@testable import Ollo

/// ollo:// links that start or stop recording ask first unless Ollo was already in front.
@MainActor @Suite struct LinkCommandTests {
    let now = Date()

    @Test func recordAndMuteFromALinkAskWhenOlloWasntInFront() {
        for command in [Command.record, .mute] {
            #expect(AppDelegate.linkNeedsConfirmation(command, activeSince: nil, now: now))
            // The link itself brought Ollo to the front a moment ago: that isn't the person using it.
            #expect(AppDelegate.linkNeedsConfirmation(command, activeSince: now.addingTimeInterval(-0.3), now: now))
        }
    }

    @Test func noQuestionWhenOlloWasAlreadyInFront() {
        #expect(!AppDelegate.linkNeedsConfirmation(.record, activeSince: now.addingTimeInterval(-30), now: now))
    }

    @Test func otherCommandsNeverAsk() {
        for command in [Command.open, .note, .sync, .search, .ask] {
            #expect(!AppDelegate.linkNeedsConfirmation(command, activeSince: nil, now: now))
        }
    }
}
