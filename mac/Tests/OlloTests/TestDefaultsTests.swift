import Foundation
import Testing

/// The tests' own defaults never reach the real ~/Library/Preferences: nothing named ollo-tests-* appears there.
/// cfprefsd writes some files only after the test process has ended, so the second check also finds what an
/// earlier run left behind.
@Suite struct TestDefaultsTests {
    static let preferences = FileManager.default.homeDirectoryForCurrentUser.appendingPathComponent("Library/Preferences")

    @Test func theHelpersWriteNothingInPreferences() async throws {
        let (name, d) = TestDefaults.make()
        d.set("local", forKey: "Mode")
        d.set(1, forKey: "KeySettingsVersion")
        d.set(true, forKey: "Flag")
        d.removeObject(forKey: "Flag")
        #expect(d.string(forKey: "Mode") == "local")
        #expect(d.integer(forKey: "KeySettingsVersion") == 1)
        #expect(d.object(forKey: "Flag") == nil)
        d.synchronize()
        let file = Self.preferences.appendingPathComponent("\(name).plist")
        try await Task.sleep(for: .milliseconds(500))
        #expect(!FileManager.default.fileExists(atPath: file.path), "\(file.path) was written")
        TestDefaults.remove(name)
    }

    @Test func noRunLeftAnythingInPreferences() throws {
        let left = try FileManager.default.contentsOfDirectory(atPath: Self.preferences.path).filter { $0.hasPrefix("ollo-tests-") }
        #expect(left.isEmpty, "left in ~/Library/Preferences: \(left.prefix(3).joined(separator: ", "))")
    }
}
