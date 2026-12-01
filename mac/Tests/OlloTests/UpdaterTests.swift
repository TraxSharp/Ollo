import Foundation
import Testing
@testable import Ollo

/// Updates are on only in a build that carries the key its updates are signed with.
@Suite struct UpdaterTests {
    @Test func onlyWithAFeedAndAKey() {
        let feed = "https://github.com/TraxSharp/Ollo/releases/latest/download/appcast.xml"
        #expect(Updater.isConfigured(["SUFeedURL": feed, "SUPublicEDKey": "pfIShU4dEXqPd5ObYNfDBiQWcXozk7estwzTnF9BamQ="]))
        #expect(!Updater.isConfigured(["SUFeedURL": feed]))
        #expect(!Updater.isConfigured(["SUFeedURL": feed, "SUPublicEDKey": "  "]))
        #expect(!Updater.isConfigured(["SUPublicEDKey": "pfIShU4dEXqPd5ObYNfDBiQWcXozk7estwzTnF9BamQ="]))
    }
}
