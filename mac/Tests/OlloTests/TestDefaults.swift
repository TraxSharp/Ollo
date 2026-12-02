import Foundation

/// Defaults of the tests' own (never the app's), kept in memory only: a suite on disk, even one removed at once,
/// left a file in ~/Library/Preferences, written by cfprefsd after the test had ended. TestDefaultsTests checks
/// nothing lands there.
enum TestDefaults {
    static func make() -> (name: String, defaults: UserDefaults) {
        ("ollo-tests-\(UUID().uuidString)", MemoryDefaults())
    }

    /// Nothing to remove: the values went with the object. Kept so each test says when it is done with them.
    static func remove(_ name: String) {}
}

/// UserDefaults that reads and writes a dictionary, and never cfprefsd.
final class MemoryDefaults: UserDefaults, @unchecked Sendable {
    private var values: [String: Any] = [:]

    init() {
        // A suite name that is never written to: every read and write below stays in `values`.
        super.init(suiteName: "ollo-tests-memory")!
    }

    override func object(forKey key: String) -> Any? { values[key] }
    override func set(_ value: Any?, forKey key: String) { values[key] = value }
    override func removeObject(forKey key: String) { values[key] = nil }
    override func string(forKey key: String) -> String? { values[key] as? String }
    override func data(forKey key: String) -> Data? { values[key] as? Data }
    override func integer(forKey key: String) -> Int { (values[key] as? NSNumber)?.intValue ?? Int((values[key] as? String) ?? "") ?? 0 }
    override func bool(forKey key: String) -> Bool { (values[key] as? NSNumber)?.boolValue ?? ["yes", "true", "1"].contains((values[key] as? String)?.lowercased() ?? "") }
    override func double(forKey key: String) -> Double { (values[key] as? NSNumber)?.doubleValue ?? 0 }
    override func set(_ value: Int, forKey key: String) { values[key] = value }
    override func set(_ value: Bool, forKey key: String) { values[key] = value }
    override func set(_ value: Double, forKey key: String) { values[key] = value }
    override func dictionaryRepresentation() -> [String: Any] { values }
    override func synchronize() -> Bool { true }
}
