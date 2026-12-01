import Foundation
import Testing
@testable import Ollo

/// The speech tools are downloaded only once someone has said yes, and the question says what comes from where.
@Suite struct SpeechConsentTests {
    @Test func asksOnlyBeforeTheFirstDownload() {
        #expect(SpeechTools.next(ready: false, consent: nil) == .ask)
        #expect(SpeechTools.next(ready: false, consent: .granted) == .download)
        #expect(SpeechTools.next(ready: false, consent: .declined) == .skip)
        // Downloaded already (before there was a question, too): never asks.
        for consent in [nil, SpeechConsent.granted, .declined] {
            #expect(SpeechTools.next(ready: true, consent: consent) == .ready)
        }
    }

    @Test func theAnswerIsRemembered() {
        let name = "ollo-tests-\(UUID().uuidString)"
        let d = UserDefaults(suiteName: name)!
        defer { d.removePersistentDomain(forName: name) }
        #expect(SpeechConsent.stored(in: d) == nil)
        SpeechConsent.declined.store(in: d)
        #expect(SpeechConsent.stored(in: d) == .declined)
        SpeechConsent.granted.store(in: d)
        #expect(SpeechConsent.stored(in: d) == .granted)
    }

    @Test func thePlanListsEachItemWithItsHostAndSize() {
        let plan = SpeechTools.plan
        #expect(plan.items.count == SpeechTools.items.count)
        #expect(plan.total == SpeechTools.items.reduce(0) { $0 + $1.bytes })
        #expect(plan.total > 500_000_000 && plan.total < 700_000_000)
        #expect(Set(plan.items.map(\.host)) == ["github.com", "ffmpeg.martin-riedl.de"])
        for item in SpeechTools.items {
            #expect(item.url.scheme == "https")
            #expect(item.bytes > 0)
        }
    }

    @Test func thePlanSaysWhereItGoesAndThatItIsChecked() {
        let text = SpeechTools.plan.text
        #expect(text.contains("Application Support/Ollo/stt"))
        #expect(text.contains("SHA-256"))
        #expect(text.contains("github.com"))
        #expect(text.contains("ffmpeg.martin-riedl.de"))
        #expect(text.contains(SpeechTools.plan.size(SpeechTools.plan.total)))
        for item in SpeechTools.items { #expect(text.contains(item.title)) }
    }
}
