import Foundation
import Sparkle
import Testing
@testable import Ollo

/// The release build's settings must pass Sparkle's own launch checks. A combination Sparkle rejects shows "Unable to
/// Check For Updates" at every launch and leaves updates off, and checking that a key is present can't catch it: this
/// starts the real updater on a bundle carrying Ollo's Info.plist, stamped with the release key as build.sh does.
@MainActor @Suite struct SparkleStartsTests {
    /// One fixed domain for the throwaway bundle, so the defaults Sparkle writes on start never pile up.
    static let id = "net.traxsharp.ollo.sparkle-check"

    @Test func theReleaseSettingsPassSparklesLaunchChecks() throws {
        let fm = FileManager.default
        let root = fm.temporaryDirectory.appendingPathComponent("sparkle-check-\(UUID().uuidString)")
        defer { try? fm.removeItem(at: root) }
        let app = root.appendingPathComponent("Ollo.app")
        try fm.createDirectory(at: app.appendingPathComponent("Contents/MacOS"), withIntermediateDirectories: true)

        let resources = URL(fileURLWithPath: #filePath).deletingLastPathComponent().appendingPathComponent("../../Resources")
        var info = try #require(NSDictionary(contentsOf: resources.appendingPathComponent("Info.plist")) as? [String: Any])
        let key = try String(contentsOf: resources.appendingPathComponent("sparkle-public-key.txt"), encoding: .utf8)
        info["SUPublicEDKey"] = key.trimmingCharacters(in: .whitespacesAndNewlines) // what build.sh --release stamps
        info["CFBundleIdentifier"] = Self.id
        info["SUEnableAutomaticChecks"] = false // start only; no check goes out
        #expect((info as NSDictionary).write(to: app.appendingPathComponent("Contents/Info.plist"), atomically: true))

        let bundle = try #require(Bundle(url: app))
        let updater = SPUUpdater(hostBundle: bundle, applicationBundle: bundle,
                                 userDriver: SPUStandardUserDriver(hostBundle: bundle, delegate: nil), delegate: nil)
        #expect(throws: Never.self) { try updater.start() }
    }
}
