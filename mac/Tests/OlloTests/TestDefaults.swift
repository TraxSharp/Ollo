import Foundation

/// Defaults suites of the tests' own (never the app's), and their removal: the domain, and the file cfprefsd leaves
/// in ~/Library/Preferences.
enum TestDefaults {
    static func make() -> (name: String, defaults: UserDefaults) {
        let name = "ollo-tests-\(UUID().uuidString)"
        let defaults = UserDefaults(suiteName: name)!
        defaults.removePersistentDomain(forName: name)
        return (name, defaults)
    }

    static func remove(_ name: String) {
        UserDefaults().removePersistentDomain(forName: name)
        let file = FileManager.default.homeDirectoryForCurrentUser.appendingPathComponent("Library/Preferences/\(name).plist")
        try? FileManager.default.removeItem(at: file)
    }
}
