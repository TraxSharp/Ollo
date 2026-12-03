import Foundation
import Testing
@testable import Ollo

/// The page's cache is emptied once per version: on the first launch of an update, and not again.
@MainActor
struct PageCacheTests {
    @Test func emptiedOnceForEachVersion() {
        let (name, defaults) = TestDefaults.make()
        defer { TestDefaults.remove(name) }
        #expect(PageCache.changed(to: "0.5.0 (5)", in: defaults), "a cache from before this check is emptied")
        #expect(!PageCache.changed(to: "0.5.0 (5)", in: defaults), "and not again on the next launch")
        #expect(PageCache.changed(to: "0.5.1 (6)", in: defaults), "an update empties it")
        #expect(!PageCache.changed(to: "0.5.1 (6)", in: defaults))
    }

    @Test func notOutsideABundle() {
        let (name, defaults) = TestDefaults.make()
        defer { TestDefaults.remove(name) }
        #expect(!PageCache.changed(to: nil, in: defaults))
        #expect(defaults.string(forKey: PageCache.versionKey) == nil)
    }
}
