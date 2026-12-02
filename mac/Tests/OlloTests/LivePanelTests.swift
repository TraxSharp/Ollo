import AppKit
import Testing
import WebKit
@testable import Ollo

/// The live panel: its page's address, where it goes and how big it gets, and when it shows and hides by itself.
@Suite struct LivePanelPageTests {
    @Test func thePanelsPageIsTheServersOwnWithItsView() {
        #expect(LivePanelPage.url(server: URL(string: "http://127.0.0.1:5410")!).absoluteString == "http://127.0.0.1:5410/?view=live-panel")
        #expect(LivePanelPage.url(server: URL(string: "https://ollo.tail1234.ts.net")!).absoluteString == "https://ollo.tail1234.ts.net/?view=live-panel")
        // Whatever path or query the server's address had, the panel's is its own.
        #expect(LivePanelPage.url(server: URL(string: "https://ollo.example.ts.net/meetings?x=1#top")!).absoluteString
            == "https://ollo.example.ts.net/?view=live-panel")
    }

    @Test func itStaysOnThatPage() {
        let server = URL(string: "http://127.0.0.1:5410")!
        #expect(LivePanelPage.isPanelPage(LivePanelPage.url(server: server), server: server))
        #expect(LivePanelPage.isPanelPage(URL(string: "http://127.0.0.1:5410/?view=live-panel&meeting=3"), server: server))
        // Elsewhere on the server is the window's; another port, host or scheme isn't the server at all.
        #expect(!LivePanelPage.isPanelPage(URL(string: "http://127.0.0.1:5410/"), server: server))
        #expect(!LivePanelPage.isPanelPage(URL(string: "http://127.0.0.1:5410/?view=meetings"), server: server))
        #expect(!LivePanelPage.isPanelPage(URL(string: "http://127.0.0.1:5411/?view=live-panel"), server: server))
        #expect(!LivePanelPage.isPanelPage(URL(string: "http://localhost:5410/?view=live-panel"), server: server))
        #expect(!LivePanelPage.isPanelPage(URL(string: "https://127.0.0.1:5410/?view=live-panel"), server: server))
        #expect(!LivePanelPage.isPanelPage(URL(string: "https://evil.example/?view=live-panel"), server: server))
        // Signed out (the server stopped): nowhere.
        #expect(!LivePanelPage.isPanelPage(LivePanelPage.url(server: server), server: nil))
    }
}

@Suite struct LivePanelFrameTests {
    let screen = NSRect(x: 0, y: 0, width: 1512, height: 944)

    @Test func theFirstTimeItGoesTopRightAtItsDefaultSize() {
        let f = LivePanelFrame.restore(nil, screens: [screen])
        #expect(f.size == LivePanelFrame.defaultSize)
        #expect(f.maxX == screen.maxX - LivePanelFrame.inset && f.maxY == screen.maxY - LivePanelFrame.inset)
        // Something unreadable in the defaults counts as nothing.
        #expect(LivePanelFrame.restore("left of the clock", screens: [screen]) == f)
        #expect(LivePanelFrame.restore("1 2 0 5", screens: [screen]) == f)
        #expect(LivePanelFrame.restore("1 2 nan 5", screens: [screen]) == f)
    }

    @Test func whereItWasLeftComesBack() {
        let left = NSRect(x: 100, y: 120, width: 400, height: 600)
        #expect(LivePanelFrame.decode(LivePanelFrame.encode(left)) == left)
        #expect(LivePanelFrame.restore(LivePanelFrame.encode(left), screens: [screen]) == left)
    }

    @Test func itsSizeStaysWithinBounds() {
        let tiny = LivePanelFrame.clamp(NSRect(x: 100, y: 100, width: 50, height: 60), screens: [screen])
        #expect(tiny.size == LivePanelFrame.minSize)
        let huge = LivePanelFrame.clamp(NSRect(x: 0, y: 0, width: 5000, height: 5000), screens: [NSRect(x: 0, y: 0, width: 3000, height: 2000)])
        #expect(huge.size == LivePanelFrame.maxSize)
        // And never larger than the screen it's on.
        let small = NSRect(x: 0, y: 0, width: 800, height: 500)
        #expect(LivePanelFrame.clamp(NSRect(x: 0, y: 0, width: 700, height: 900), screens: [small]).height == 500)
    }

    @Test func itIsBroughtBackOnAScreen() {
        // Hanging off the right and the top: moved in, size kept.
        let off = LivePanelFrame.clamp(NSRect(x: 1400, y: 800, width: 360, height: 560), screens: [screen])
        #expect(off == NSRect(x: screen.maxX - 360, y: screen.maxY - 560, width: 360, height: 560))
        // On a second screen that's still there: stays on it.
        let right = NSRect(x: 1512, y: 0, width: 1920, height: 1080)
        let there = NSRect(x: 2000, y: 300, width: 360, height: 560)
        #expect(LivePanelFrame.clamp(there, screens: [screen, right]) == there)
        // That screen unplugged: back on the first one.
        let back = LivePanelFrame.clamp(there, screens: [screen])
        #expect(screen.contains(back) && back.size == there.size)
    }
}

@Suite struct LivePanelRuleTests {
    @Test func itOpensOnAStartAndClosesLaterOnAStop() {
        #expect(LivePanelRule.step(wasRecording: false, recording: true, whileRecording: true) == .show)
        #expect(LivePanelRule.step(wasRecording: true, recording: false, whileRecording: true) == .hideLater)
        #expect(LivePanelRule.hideAfter == .seconds(60))
    }

    @Test func aMuteIsNotAStartOrAStop() {
        #expect(LivePanelRule.step(wasRecording: true, recording: true, whileRecording: true) == .nothing)
        #expect(LivePanelRule.step(wasRecording: false, recording: false, whileRecording: true) == .nothing)
    }

    @Test func turnedOffItDoesNeither() {
        #expect(LivePanelRule.step(wasRecording: false, recording: true, whileRecording: false) == .nothing)
        #expect(LivePanelRule.step(wasRecording: true, recording: false, whileRecording: false) == .nothing)
    }

    @Test func aRecordingStartedAgainWithinTheMinuteKeepsItOpen() {
        #expect(LivePanelRule.hideNow(recording: false, whileRecording: true))
        #expect(!LivePanelRule.hideNow(recording: true, whileRecording: true))
        #expect(!LivePanelRule.hideNow(recording: false, whileRecording: false))
    }

    @Test func onByDefault() {
        let (name, defaults) = TestDefaults.make()
        defer { TestDefaults.remove(name) }
        #expect(LivePanelRule.whileRecording(defaults))
        LivePanelRule.setWhileRecording(false, defaults)
        #expect(!LivePanelRule.whileRecording(defaults))
        LivePanelRule.setWhileRecording(true, defaults)
        #expect(LivePanelRule.whileRecording(defaults))
    }

    @Test func itsShortcutAndLink() {
        #expect(Command.panel.link == "ollo://panel")
        // Shortcuts are registered by their place in the list: the panel's came last, so none set before moved.
        #expect(Command.allCases.last == .panel)
        #expect(Command.allCases.firstIndex(of: .ask) == 6)
    }
}

/// The panel's alert() and confirm() reach it, as the window's do (MainWindowDelegateTests).
@Suite struct LivePanelDelegateTests {
    @Test func alertAndConfirmAreTheProtocolsOwn() {
        #expect(LivePanel.instancesRespond(to: #selector(WKUIDelegate.webView(_:runJavaScriptAlertPanelWithMessage:initiatedByFrame:completionHandler:))))
        #expect(LivePanel.instancesRespond(to: #selector(WKUIDelegate.webView(_:runJavaScriptConfirmPanelWithMessage:initiatedByFrame:completionHandler:))))
    }
}
