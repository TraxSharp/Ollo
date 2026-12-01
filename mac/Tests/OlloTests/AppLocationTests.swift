import Foundation
import Testing
@testable import Ollo

/// When the app offers to move itself to Applications: run from a disk image or a translocated copy.
@Suite struct AppLocationTests {
    @Test func offersToMoveFromADiskImageOrATranslocatedCopy() {
        #expect(AppLocation.needsMove("/Volumes/Ollo 1.2.3/Ollo.app"))
        #expect(AppLocation.needsMove("/private/var/folders/xy/abc/T/AppTranslocation/1234-5678/d/Ollo.app"))
        #expect(!AppLocation.needsMove("/Applications/Ollo.app"))
        #expect(!AppLocation.needsMove("/Users/someone/Applications/Ollo.app"))
        #expect(!AppLocation.needsMove("/Users/someone/Repos/Ollo/mac/build/Ollo.app"))
    }
}
