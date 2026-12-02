import AVFoundation
import CoreAudio

/// The call's side of a recording without BlackHole: everything this Mac plays (the call app, a browser tab), heard
/// through a Core Audio process tap (macOS 14.4 and later), mixed to one channel. Ollo's own sound is left out.
/// You go on hearing the call as usual: nothing is re-routed.
///
/// The page asks for it while it records ("Everything this Mac plays"); the samples go to the page in pieces of about
/// 50 ms, which puts them on the recording's right channel where BlackHole's used to go (web/src/recorder/capture.ts).
/// macOS asks once for "System Audio Recording"; until it is allowed the tap hears silence.
final class SystemAudio: @unchecked Sendable {
    /// Whether this Mac can tap its sound (macOS 14.4 and later).
    static var available: Bool {
        if #available(macOS 14.4, *) { return true }
        return false
    }

    struct Failure: LocalizedError {
        let message: String
        var errorDescription: String? { message }
    }

    /// Each piece: 16-bit samples at `rate`, one channel.
    private let onPiece: (Data, Double) -> Void
    private let queue = DispatchQueue(label: "ollo.system-audio", qos: .userInitiated)
    private var tap = AudioObjectID(kAudioObjectUnknown)
    private var device = AudioObjectID(kAudioObjectUnknown)
    private var proc: AudioDeviceIOProcID?
    private var rate: Double = 48_000
    private var pending = Data()

    init(onPiece: @escaping (Data, Double) -> Void) {
        self.onPiece = onPiece
    }

    deinit { stop() }

    func start() throws {
        guard #available(macOS 14.4, *) else { throw Failure(message: "Recording what this Mac plays needs macOS 14.4 or later. Use BlackHole instead.") }
        stop()

        // Everything playing, in one channel, apart from Ollo itself.
        var own = AudioObjectID(kAudioObjectUnknown)
        var pid = getpid()
        _ = Self.get(AudioObjectID(kAudioObjectSystemObject), kAudioHardwarePropertyTranslatePIDToProcessObject, &own, qualifier: &pid)
        let description = CATapDescription(monoGlobalTapButExcludeProcesses: own == kAudioObjectUnknown ? [] : [own])
        description.uuid = UUID()
        description.isPrivate = true
        description.muteBehavior = .unmuted
        try check(AudioHardwareCreateProcessTap(description, &tap), "start listening to this Mac's sound")

        // A tap is read through a private aggregate device built around the output sound plays on: the default output,
        // not the "system output" macOS keeps for alerts, which can be another device altogether (a virtual one such as
        // Steam's, with inputs of its own). The aggregate's clock follows it.
        var output = AudioObjectID(kAudioObjectUnknown)
        try check(Self.get(AudioObjectID(kAudioObjectSystemObject), kAudioHardwarePropertyDefaultOutputDevice, &output),
                  "find this Mac's speakers")
        // The aggregate's input buffers are the output device's own inputs first, if it has any, then the tap's.
        let tapBuffer = Self.inputStreamCount(output)
        var uid: CFString = "" as CFString
        try check(Self.get(output, kAudioDevicePropertyDeviceUID, &uid), "find this Mac's speakers")
        let aggregate: [String: Any] = [
            kAudioAggregateDeviceNameKey: "Ollo call audio",
            kAudioAggregateDeviceUIDKey: UUID().uuidString,
            kAudioAggregateDeviceMainSubDeviceKey: uid as String,
            kAudioAggregateDeviceIsPrivateKey: true,
            kAudioAggregateDeviceIsStackedKey: false,
            kAudioAggregateDeviceTapAutoStartKey: true,
            kAudioAggregateDeviceSubDeviceListKey: [[kAudioSubDeviceUIDKey: uid as String]],
            kAudioAggregateDeviceTapListKey: [[kAudioSubTapDriftCompensationKey: true,
                                               kAudioSubTapUIDKey: description.uuid.uuidString]],
        ]
        try check(AudioHardwareCreateAggregateDevice(aggregate as CFDictionary, &device), "start listening to this Mac's sound")

        var format = AudioStreamBasicDescription()
        try check(Self.get(tap, kAudioTapPropertyFormat, &format), "read the sound's format")
        rate = format.mSampleRate > 0 ? format.mSampleRate : 48_000
        let channels = max(1, Int(format.mChannelsPerFrame))
        let interleaved = format.mFormatFlags & kAudioFormatFlagIsNonInterleaved == 0
        let piece = Int(rate / 20) * 2 // bytes in 50 ms of 16-bit mono

        try check(AudioDeviceCreateIOProcIDWithBlock(&proc, device, queue) { [weak self] _, input, _, _, _ in
            guard let self else { return }
            let buffers = UnsafeMutableAudioBufferListPointer(UnsafeMutablePointer(mutating: input))
            guard let index = Self.tapIndex(buffers: buffers.count, deviceInputs: tapBuffer) else { return }
            let first = buffers[index]
            guard let raw = first.mData else { return }
            let floats = raw.assumingMemoryBound(to: Float.self)
            let frames = Int(first.mDataByteSize) / MemoryLayout<Float>.size / (interleaved ? channels : 1)
            var out = [Int16](repeating: 0, count: frames)
            for i in 0..<frames {
                // Mono already, unless the tap says otherwise: then the channels are averaged.
                var v: Float = 0
                if interleaved {
                    for c in 0..<channels { v += floats[i * channels + c] }
                    v /= Float(channels)
                } else {
                    v = floats[i]
                }
                out[i] = Int16(max(-1, min(1, v)) * 32767)
            }
            out.withUnsafeBytes { self.pending.append(contentsOf: $0) }
            if self.pending.count >= piece {
                let data = self.pending
                self.pending = Data()
                self.onPiece(data, self.rate)
            }
        }, "start listening to this Mac's sound")
        try check(AudioDeviceStart(device, proc), "start listening to this Mac's sound")
    }

    func stop() {
        if let proc, device != kAudioObjectUnknown {
            AudioDeviceStop(device, proc)
            AudioDeviceDestroyIOProcID(device, proc)
        }
        proc = nil
        if device != kAudioObjectUnknown { AudioHardwareDestroyAggregateDevice(device) }
        device = AudioObjectID(kAudioObjectUnknown)
        if #available(macOS 14.4, *), tap != kAudioObjectUnknown { AudioHardwareDestroyProcessTap(tap) }
        tap = AudioObjectID(kAudioObjectUnknown)
        queue.sync { pending = Data() }
    }

    /// Asks macOS for the permission once (it shows its prompt the first time a tap starts), then stops.
    static func askPermission() {
        guard available else { return }
        let probe = SystemAudio { _, _ in }
        try? probe.start()
        DispatchQueue.main.asyncAfter(deadline: .now() + 1) { probe.stop() }
    }

    /// Which of the aggregate's input buffers is the tap's: the one after the output device's own inputs. With fewer
    /// buffers than that (the device's inputs went away), the last one; with none, nothing to read.
    static func tapIndex(buffers: Int, deviceInputs: Int) -> Int? {
        guard buffers > 0 else { return nil }
        return min(max(0, deviceInputs), buffers - 1)
    }

    /// How many input streams a device has (an output device usually has none).
    private static func inputStreamCount(_ device: AudioObjectID) -> Int {
        var address = AudioObjectPropertyAddress(mSelector: kAudioDevicePropertyStreams, mScope: kAudioObjectPropertyScopeInput,
                                                 mElement: kAudioObjectPropertyElementMain)
        var size: UInt32 = 0
        guard AudioObjectGetPropertyDataSize(device, &address, 0, nil, &size) == noErr else { return 0 }
        return Int(size) / MemoryLayout<AudioStreamID>.size
    }

    private func check(_ status: OSStatus, _ doing: String) throws {
        guard status == noErr else {
            stop()
            throw Failure(message: "Ollo couldn't \(doing) (Core Audio error \(status)).")
        }
    }

    private static func get<T>(_ object: AudioObjectID, _ selector: AudioObjectPropertySelector, _ value: inout T) -> OSStatus {
        var address = AudioObjectPropertyAddress(mSelector: selector, mScope: kAudioObjectPropertyScopeGlobal, mElement: kAudioObjectPropertyElementMain)
        var size = UInt32(MemoryLayout<T>.size)
        return AudioObjectGetPropertyData(object, &address, 0, nil, &size, &value)
    }

    private static func get<T, Q>(_ object: AudioObjectID, _ selector: AudioObjectPropertySelector, _ value: inout T, qualifier: inout Q) -> OSStatus {
        var address = AudioObjectPropertyAddress(mSelector: selector, mScope: kAudioObjectPropertyScopeGlobal, mElement: kAudioObjectPropertyElementMain)
        var size = UInt32(MemoryLayout<T>.size)
        return AudioObjectGetPropertyData(object, &address, UInt32(MemoryLayout<Q>.size), &qualifier, &size, &value)
    }
}
