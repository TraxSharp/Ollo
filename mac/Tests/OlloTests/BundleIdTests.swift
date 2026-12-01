import Foundation
import Testing
@testable import Ollo

/// The app's ids: its bundle id, its link scheme's name and the sync job's label all rest on the one domain.
@Suite struct BundleIdTests {
    let plist: [String: Any] = {
        let url = URL(fileURLWithPath: #filePath).deletingLastPathComponent().appendingPathComponent("../../Resources/Info.plist")
        return (NSDictionary(contentsOf: url) as? [String: Any]) ?? [:]
    }()

    @MainActor @Test func theBundleIdAndItsDerivedIds() {
        #expect(plist["CFBundleIdentifier"] as? String == "net.traxsharp.ollo")
        let types = plist["CFBundleURLTypes"] as? [[String: Any]]
        #expect(types?.first?["CFBundleURLName"] as? String == "net.traxsharp.ollo.commands")
        #expect(SyncJob.label == "net.traxsharp.ollo.sync")
    }

    @Test func updatesComeFromTheReleasesFeed() {
        #expect(plist["SUFeedURL"] as? String == "https://github.com/TraxSharp/Ollo/releases/latest/download/appcast.xml")
    }
}
