import Testing
@testable import Ollo

/// Which of the tap's aggregate input buffers holds the Mac's sound. On a Mac whose output device has inputs of its
/// own (a virtual device such as Steam Streaming Speakers), those come first and are silent; reading buffer 0 there
/// recorded nothing from the call.
@Suite struct SystemAudioTests {
    @Test func anOutputWithNoInputsGivesTheFirstBuffer() {
        #expect(SystemAudio.tapIndex(buffers: 1, deviceInputs: 0) == 0)
    }

    @Test func theTapComesAfterTheOutputDevicesOwnInputs() {
        #expect(SystemAudio.tapIndex(buffers: 2, deviceInputs: 1) == 1)
        #expect(SystemAudio.tapIndex(buffers: 3, deviceInputs: 2) == 2)
    }

    @Test func fewerBuffersThanExpectedReadsTheLast() {
        #expect(SystemAudio.tapIndex(buffers: 1, deviceInputs: 2) == 0)
    }

    @Test func noBuffersReadsNothing() {
        #expect(SystemAudio.tapIndex(buffers: 0, deviceInputs: 0) == nil)
    }
}
