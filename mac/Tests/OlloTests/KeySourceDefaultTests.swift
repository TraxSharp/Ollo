import Testing
@testable import Ollo

/// A fresh install stores nothing and asks for no password: the Keychain is something you choose in Settings, since
/// macOS asks for your password whenever a newly signed copy of Ollo (every update, while it has no Developer ID)
/// reads Keychain items.
@MainActor @Suite struct KeySourceDefaultTests {
    @Test func aNewInstallKeepsItsKeysNowhere() {
        #expect(KeySource.standard == .nothing)
    }

    @Test func choosingTheKeychainSaysMacOSWillAskForYourPassword() {
        #expect(KeySource.keychainNote.localizedCaseInsensitiveContains("password"))
    }
}
