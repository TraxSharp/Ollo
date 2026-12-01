import Foundation
import Testing
@testable import Ollo

/// Settings from before the three key sources become the new ones, once. Each test uses its own defaults suite,
/// never the app's.
@Suite final class KeyMigrationTests {
    private var made: [String] = []

    deinit { made.forEach(TestDefaults.remove) }

    private func suite() -> UserDefaults {
        let (name, d) = TestDefaults.make()
        made.append(name)
        return d
    }

    @Test func onePasswordItemsBecomeCommands() {
        let d = suite()
        d.set("remote", forKey: "Mode")
        d.set("onePassword", forKey: "KeySource")
        d.set("op://Private/Ollo user key/password", forKey: "UserKeyRef")
        d.set("op://Private/Ollo sync key/password", forKey: "SyncKeyRef")
        d.set("/opt/homebrew/bin/op", forKey: "OpPath")
        let line = KeyMigration.run(d, syncJobRef: nil)
        #expect(d.string(forKey: "KeySource") == "command")
        #expect(d.string(forKey: "UserKeyCommand") == "op read --no-newline \"op://Private/Ollo user key/password\"")
        #expect(d.string(forKey: "SyncKeyCommand") == "op read --no-newline \"op://Private/Ollo sync key/password\"")
        for gone in ["UserKeyRef", "SyncKeyRef", "OpPath"] { #expect(d.object(forKey: gone) == nil) }
        #expect(line?.contains("command") == true)
    }

    @Test func anOpSomewhereElseKeepsItsPath() {
        let d = suite()
        d.set("onePassword", forKey: "KeySource")
        d.set("op://V/U/password", forKey: "UserKeyRef")
        d.set("op://V/S/password", forKey: "SyncKeyRef")
        d.set("/Users/me/bin/op", forKey: "OpPath")
        _ = KeyMigration.run(d, syncJobRef: nil)
        #expect(d.string(forKey: "UserKeyCommand") == "\"/Users/me/bin/op\" read --no-newline \"op://V/U/password\"")
    }

    @Test func aReferenceIsQuotedForTheShell() {
        #expect(KeyMigration.quote("op://V/a \"b\" $c/password") == "\"op://V/a \\\"b\\\" \\$c/password\"")
    }

    @Test func theSyncJobsItemIsUsedWhenNoneWasSet() {
        // From before there was a choice: no source chosen, but the sync job's 1Password item.
        let d = suite()
        d.set("remote", forKey: "Mode")
        _ = KeyMigration.run(d, syncJobRef: "op://V/Ollo sync key/password")
        #expect(d.string(forKey: "KeySource") == "command")
        #expect(d.string(forKey: "UserKeyCommand") == "op read --no-newline \"op://V/Ollo user key/password\"")
        #expect(d.string(forKey: "SyncKeyCommand") == "op read --no-newline \"op://V/Ollo sync key/password\"")
    }

    @Test func freshAndAskBecomeNothing() {
        for old in ["fresh", "ask"] {
            let d = suite()
            d.set(old, forKey: "KeySource")
            #expect(KeyMigration.run(d, syncJobRef: nil) != nil)
            #expect(d.string(forKey: "KeySource") == "nothing")
        }
    }

    @Test func currentSettingsAreLeftAlone() {
        for source in ["keychain", "nothing", "command"] {
            let d = suite()
            d.set("local", forKey: "Mode")
            d.set(source, forKey: "KeySource")
            d.set("pass show ollo/user-key", forKey: "UserKeyCommand")
            #expect(KeyMigration.run(d, syncJobRef: nil) == nil)
            #expect(d.string(forKey: "KeySource") == source)
            #expect(d.string(forKey: "UserKeyCommand") == "pass show ollo/user-key")
        }
    }

    @Test func aNewInstallKeepsTheStandardSource() {
        // No mode yet (first launch): a sync job's item from long ago doesn't choose for it, and choosing This Mac
        // afterwards leaves the standard source (the Keychain).
        let d = suite()
        #expect(KeyMigration.run(d, syncJobRef: "op://V/Ollo sync key/password") == nil)
        d.set("local", forKey: "Mode")
        #expect(KeyMigration.run(d, syncJobRef: "op://V/Ollo sync key/password") == nil)
        #expect(d.string(forKey: "KeySource") == nil)
    }

    @Test func anUnchosenSourceKeepsWhatItMeant() {
        // On this Mac it meant fresh keys each launch; with a server, the Keychain, which is still the standard.
        let local = suite()
        local.set("local", forKey: "Mode")
        #expect(KeyMigration.run(local, syncJobRef: nil) != nil)
        #expect(local.string(forKey: "KeySource") == "nothing")
        let remote = suite()
        remote.set("remote", forKey: "Mode")
        #expect(KeyMigration.run(remote, syncJobRef: nil) == nil)
        #expect(remote.string(forKey: "KeySource") == nil)
    }

    @Test func runsOnce() {
        let d = suite()
        d.set("fresh", forKey: "KeySource")
        #expect(KeyMigration.run(d, syncJobRef: nil) != nil)
        #expect(KeyMigration.run(d, syncJobRef: nil) == nil)
    }

    @Test func everySourceFitsBothModes() {
        #expect(KeySource.allCases == [.nothing, .keychain, .command])
        #expect(KeySource.standard == .keychain)
        #expect(KeySource.nothing.name(for: .local) != KeySource.nothing.name(for: .remote))
    }
}
