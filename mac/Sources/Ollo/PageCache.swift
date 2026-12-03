import Foundation
import WebKit

/// The page's cached files, emptied once when the app's version changes. The server says how long the page may be
/// kept, but copies cached by an earlier version, sent without that, could be shown for hours after an update: an old
/// page, with its old script, on a newer server. Only cached files go; the page's own storage (its choices, the key
/// handed over in memory) stays.
@MainActor
enum PageCache {
    static let versionKey = "PageCacheVersion"

    /// The app's version and build, as the bundle states them; nil when not run from a bundle (swift run, tests).
    static var current: String? {
        guard let info = Bundle.main.infoDictionary,
              let version = info["CFBundleShortVersionString"] as? String,
              let build = info["CFBundleVersion"] as? String else { return nil }
        return "\(version) (\(build))"
    }

    /// Whether the cache was filled by another version (or by one from before this check), noting `version` as seen.
    static func changed(to version: String?, in defaults: UserDefaults) -> Bool {
        guard let version else { return false }
        if defaults.string(forKey: versionKey) == version { return false }
        defaults.set(version, forKey: versionKey)
        return true
    }

    /// Empties the web views' disk and memory caches if the version changed, then calls `then` (at once if not).
    static func emptyIfUpdated(defaults: UserDefaults = .standard, version: String? = current,
                               then: @escaping @MainActor @Sendable () -> Void) {
        guard changed(to: version, in: defaults) else { return then() }
        let types: Set<String> = [WKWebsiteDataTypeDiskCache, WKWebsiteDataTypeMemoryCache]
        // The async form: the completion handler's isolation differs between SDKs (CI builds on an older one).
        Task {
            await WKWebsiteDataStore.default().removeData(ofTypes: types, modifiedSince: .distantPast)
            then()
        }
    }
}
