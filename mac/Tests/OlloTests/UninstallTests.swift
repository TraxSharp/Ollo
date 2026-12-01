import Foundation
import Testing
@testable import Ollo

/// What Uninstall says it does with the keys and the notes repo's token.
@Suite struct UninstallTests {
    @Test func saysWhatHappensToTheKeysForEachSource() {
        #expect(Storage.keysOnUninstall(.keychain).contains("removed"))
        #expect(Storage.keysOnUninstall(.onePassword).contains("stay"))
        for source in KeySource.allCases {
            #expect(!Storage.keysOnUninstall(source).isEmpty)
        }
    }

    @Test func saysWhatHappensToTheGitToken() {
        #expect(Storage.gitTokenOnUninstall(remote: nil, appSaved: false) == nil)
        #expect(Storage.gitTokenOnUninstall(remote: "git@git.example.com:me/notes.git", appSaved: false) == nil)
        let saved = Storage.gitTokenOnUninstall(remote: "https://git.example.com/me/notes.git", appSaved: true)
        #expect(saved?.contains("removed") == true)
        let theirs = Storage.gitTokenOnUninstall(remote: "https://me:tok@git.example.com/me/notes.git", appSaved: false)
        #expect(theirs?.contains("stays") == true)
        #expect(theirs?.contains("tok") == false)
    }
}
