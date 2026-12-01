import AVFoundation
import CoreAudio

/// The Mac's audio inputs, by name (the page lists the same ones under the same names), and a level meter on one of
/// them or on what this Mac plays: Settings → Recording's Test.
enum AudioDevices {
    struct Input: Equatable {
        let id: AudioDeviceID
        let name: String
        var isBlackHole: Bool { name.localizedCaseInsensitiveContains("blackhole") }
    }

    /// Every device with an input, in the order Core Audio lists them.
    static func inputs() -> [Input] {
        var address = AudioObjectPropertyAddress(mSelector: kAudioHardwarePropertyDevices, mScope: kAudioObjectPropertyScopeGlobal,
                                                 mElement: kAudioObjectPropertyElementMain)
        var size: UInt32 = 0
        guard AudioObjectGetPropertyDataSize(AudioObjectID(kAudioObjectSystemObject), &address, 0, nil, &size) == noErr else { return [] }
        var ids = [AudioDeviceID](repeating: 0, count: Int(size) / MemoryLayout<AudioDeviceID>.size)
        guard AudioObjectGetPropertyData(AudioObjectID(kAudioObjectSystemObject), &address, 0, nil, &size, &ids) == noErr else { return [] }
        return ids.compactMap { id in
            guard inputChannels(id) > 0, let name = name(id) else { return nil }
            return Input(id: id, name: name)
        }
    }

    /// The input macOS uses unless told otherwise.
    static var defaultInput: Input? {
        var id = AudioDeviceID(0)
        var address = AudioObjectPropertyAddress(mSelector: kAudioHardwarePropertyDefaultInputDevice, mScope: kAudioObjectPropertyScopeGlobal,
                                                 mElement: kAudioObjectPropertyElementMain)
        var size = UInt32(MemoryLayout<AudioDeviceID>.size)
        guard AudioObjectGetPropertyData(AudioObjectID(kAudioObjectSystemObject), &address, 0, nil, &size, &id) == noErr,
              let name = name(id) else { return nil }
        return Input(id: id, name: name)
    }

    static var blackHole: Input? { inputs().first(where: \.isBlackHole) }

    private static func inputChannels(_ id: AudioDeviceID) -> Int {
        var address = AudioObjectPropertyAddress(mSelector: kAudioDevicePropertyStreamConfiguration, mScope: kAudioDevicePropertyScopeInput,
                                                 mElement: kAudioObjectPropertyElementMain)
        var size: UInt32 = 0
        guard AudioObjectGetPropertyDataSize(id, &address, 0, nil, &size) == noErr, size > 0 else { return 0 }
        let list = UnsafeMutableRawPointer.allocate(byteCount: Int(size), alignment: MemoryLayout<AudioBufferList>.alignment)
        defer { list.deallocate() }
        guard AudioObjectGetPropertyData(id, &address, 0, nil, &size, list) == noErr else { return 0 }
        let buffers = UnsafeMutableAudioBufferListPointer(list.assumingMemoryBound(to: AudioBufferList.self))
        return buffers.reduce(0) { $0 + Int($1.mNumberChannels) }
    }

    private static func name(_ id: AudioDeviceID) -> String? {
        var address = AudioObjectPropertyAddress(mSelector: kAudioObjectPropertyName, mScope: kAudioObjectPropertyScopeGlobal,
                                                 mElement: kAudioObjectPropertyElementMain)
        var name: Unmanaged<CFString>?
        var size = UInt32(MemoryLayout<Unmanaged<CFString>?>.size)
        guard AudioObjectGetPropertyData(id, &address, 0, nil, &size, &name) == noErr, let value = name?.takeRetainedValue() else { return nil }
        return value as String
    }
}

/// The loudness of one input, or of what this Mac plays, 0–1, for as long as it runs. Nothing is kept or sent.
final class LevelMeter: @unchecked Sendable {
    private let lock = NSLock()
    private var current: Float = 0
    private var engine: AVAudioEngine?
    private var system: SystemAudio?

    var level: Float {
        lock.lock(); defer { lock.unlock() }
        return current
    }

    /// Listens to one input device.
    func start(input: AudioDeviceID) throws {
        stop()
        let engine = AVAudioEngine()
        let node = engine.inputNode
        if let unit = node.audioUnit {
            var device = input
            AudioUnitSetProperty(unit, kAudioOutputUnitProperty_CurrentDevice, kAudioUnitScope_Global, 0, &device, UInt32(MemoryLayout<AudioDeviceID>.size))
        }
        let format = node.inputFormat(forBus: 0)
        node.installTap(onBus: 0, bufferSize: 2048, format: format) { [weak self] buffer, _ in
            guard let data = buffer.floatChannelData?[0] else { return }
            self?.set(Self.loudness((0..<Int(buffer.frameLength)).lazy.map { data[$0] }, count: Int(buffer.frameLength)))
        }
        try engine.start()
        self.engine = engine
    }

    /// Listens to what this Mac plays (the system audio tap).
    func startSystem() throws {
        stop()
        let audio = SystemAudio { [weak self] data, _ in
            let samples = data.withUnsafeBytes { Array($0.bindMemory(to: Int16.self)) }
            self?.set(Self.loudness(samples.lazy.map { Float($0) / 32768 }, count: samples.count))
        }
        try audio.start()
        system = audio
    }

    func stop() {
        engine?.inputNode.removeTap(onBus: 0)
        engine?.stop()
        engine = nil
        system?.stop()
        system = nil
        set(0)
    }

    private func set(_ value: Float) {
        lock.lock(); current = value; lock.unlock()
    }

    /// Like the page's meters: RMS in dB, -60 dB to 0 as 0–1.
    private static func loudness<S: Sequence>(_ samples: S, count: Int) -> Float where S.Element == Float {
        guard count > 0 else { return 0 }
        let sum = samples.reduce(Float(0)) { $0 + $1 * $1 }
        let db = 10 * log10(sum / Float(count) + 1e-12)
        return min(1, max(0, (db + 60) / 60))
    }
}
