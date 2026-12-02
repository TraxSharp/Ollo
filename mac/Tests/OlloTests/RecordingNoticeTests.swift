import Foundation
import Testing
@testable import Ollo

/// Before the first recording, Ollo says once what recording a call means, and remembers the answer.
@Suite struct RecordingNoticeTests {
    @Test func asksOnceThenRemembers() {
        let (name, d) = TestDefaults.make()
        defer { TestDefaults.remove(name) }
        var asked = 0
        #expect(RecordingNotice.allow(in: d) { asked += 1; return true })
        #expect(RecordingNotice.allow(in: d) { asked += 1; return true })
        #expect(asked == 1)
    }

    @Test func aCancelStopsThisRecordingAndAsksAgainNextTime() {
        let (name, d) = TestDefaults.make()
        defer { TestDefaults.remove(name) }
        var asked = 0
        #expect(!RecordingNotice.allow(in: d) { asked += 1; return false })
        #expect(RecordingNotice.allow(in: d) { asked += 1; return true })
        #expect(asked == 2)
        #expect(RecordingNotice.allow(in: d) { asked += 1; return false })
        #expect(asked == 2)
    }

    @Test func itSaysWhatRecordingACallMeans() {
        let text = RecordingNotice.text
        #expect(text.contains("Tell the people on the call"))
        #expect(text.contains("consent"))
        #expect(text.contains("Everything this Mac plays"))
        #expect(text.contains("all the sound"))
    }
}
