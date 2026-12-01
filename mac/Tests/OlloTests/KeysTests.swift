import Foundation
import Security
import Testing
@testable import Ollo

/// Reading the Keychain's answer, and making random keys. Nothing here touches the real Keychain.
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

    @Test func randomKeysAreFortyLettersAndDigits() throws {
        let key = try Keys.random()
        #expect(key.count == 40)
        #expect(Keys.looksRight(key))
        #expect(try Keys.random() != key)
    }

    @Test func aFailedRandomSourceMakesNoKey() {
        #expect(throws: Keys.Failure.self) { try Keys.random(using: { _ in errSecAllocate }) }
    }

    @Test func bytesThatWouldBiasTheKeyAreSkipped() throws {
        // 248...255 would favour the first eight letters; they are thrown away, and 0...247 map evenly.
        var calls = 0
        let key = try Keys.random(using: { bytes in
            calls += 1
            for i in bytes.indices { bytes[i] = calls == 1 ? UInt8(248 + i % 8) : 62 }
            return errSecSuccess
        })
        #expect(calls == 2)
        #expect(key == String(repeating: "A", count: 40))
    }
}
