import Foundation
import Testing
@testable import Ollo

/// Which 1Password items hold the keys: only ones someone set, never a made-up default.
@Suite struct KeyRefTests {
    @Test func noReferenceUntilOneIsSet() {
        #expect(Config.keyRef(.user, stored: nil, syncJobRef: nil) == nil)
        #expect(Config.keyRef(.sync, stored: nil, syncJobRef: nil) == nil)
        #expect(Config.keyRef(.sync, stored: "", syncJobRef: nil) == nil)
    }

    @Test func aSetReferenceIsReadAsBefore() {
        #expect(Config.keyRef(.user, stored: "op://Vault/Mine/password", syncJobRef: nil) == "op://Vault/Mine/password")
        #expect(Config.keyRef(.sync, stored: nil, syncJobRef: "op://Vault/Ollo sync key/password") == "op://Vault/Ollo sync key/password")
        #expect(Config.keyRef(.user, stored: nil, syncJobRef: "op://Vault/Ollo sync key/password") == "op://Vault/Ollo user key/password")
    }

    @Test func aNewInstallIsNeverPutOn1Password() {
        // Chose where Ollo runs on the first launch, then opened it again: the standard source, not 1Password.
        #expect(Config.earlierSource(chosen: nil, mode: .local, hasKeyRefs: false) == nil)
        #expect(Config.earlierSource(chosen: nil, mode: nil, hasKeyRefs: true) == nil)
        #expect(Config.earlierSource(chosen: .keychain, mode: .local, hasKeyRefs: true) == nil)
        // From before there was a choice: its items in 1Password stay in use.
        #expect(Config.earlierSource(chosen: nil, mode: .remote, hasKeyRefs: true) == .onePassword)
    }

    @Test func referencesAreCheckedBeforeUse() {
        #expect(OnePassword.isReference("op://Vault/Ollo user key/password"))
        #expect(!OnePassword.isReference("Ollo user key"))
        #expect(!OnePassword.isReference("op://Vault"))
        #expect(!OnePassword.isReference("op://Vault/Item/password --account x"))
    }
}
