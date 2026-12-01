import Foundation
import Security
import Testing
@testable import Ollo

/// Reading the Keychain's answer. Nothing here touches the real Keychain.
@MainActor @Suite struct KeysTests {
    @Test func onlyAMissingItemIsMissing() throws {
        #expect(try Keychain.value(status: errSecItemNotFound, data: nil, key: .user) == nil)
        #expect(try Keychain.value(status: errSecSuccess, data: Data("abc".utf8), key: .user) == "abc")
    }

    @Test func aDeniedOrLockedKeychainIsAnError() {
        for status in [errSecUserCanceled, errSecAuthFailed, errSecInteractionNotAllowed] {
            #expect(throws: Keys.Failure.self, "\(status)") { try Keychain.value(status: status, data: nil, key: .sync) }
        }
    }
}
