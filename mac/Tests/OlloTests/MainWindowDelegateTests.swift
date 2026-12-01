import Testing
import WebKit
@testable import Ollo

/// The page's alert() and confirm() reach Ollo: WebKit finds the delegate methods under their Objective-C names. A
/// method that only nearly matches the protocol (a closure typed for another SDK) compiles with a warning and is
/// never called, and then confirm() answers No by itself.
@Suite struct MainWindowDelegateTests {
    @Test func alertAndConfirmAreTheProtocolsOwn() {
        #expect(MainWindow.instancesRespond(to: #selector(WKUIDelegate.webView(_:runJavaScriptAlertPanelWithMessage:initiatedByFrame:completionHandler:))))
        #expect(MainWindow.instancesRespond(to: #selector(WKUIDelegate.webView(_:runJavaScriptConfirmPanelWithMessage:initiatedByFrame:completionHandler:))))
        #expect(MainWindow.instancesRespond(to: #selector(WKUIDelegate.webView(_:runOpenPanelWith:initiatedByFrame:completionHandler:))))
    }
}
