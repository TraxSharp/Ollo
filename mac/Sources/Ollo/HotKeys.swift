import AppKit
import Carbon.HIToolbox

/// What the app can do from anywhere: a global shortcut (set in Settings, none by default, so nothing clashes with
/// Raycast, Alfred or the system), an ollo:// link (for Raycast quicklinks, Shortcuts, scripts) and the menu bar.
enum Command: String, CaseIterable, Codable {
    // New ones go last: a shortcut's id is its place in this list.
    case open, record, note, mute, sync, search, ask, panel

    var title: String {
        switch self {
        case .open: "Show or hide Ollo"
        case .record: "Record, or stop recording"
        case .note: "Note at this moment"
        case .mute: "Mute or unmute me"
        case .sync: "Sync notes now"
        case .search: "Search"
        case .ask: "Ask your meetings"
        case .panel: "Show or hide the live panel"
        }
    }

    /// ollo://<rawValue>
    var link: String { "ollo://\(rawValue)" }
}

/// A shortcut: a key and its modifiers, as Carbon wants them, plus how to show it (⌃⌥⌘R).
struct KeyCombo: Codable, Equatable {
    var keyCode: UInt32
    var modifiers: UInt32
    var display: String
}

/// The global shortcuts, registered with the system's hot key service (RegisterEventHotKey): no Accessibility
/// permission, and a shortcut another app already holds is reported, not taken.
@MainActor
final class HotKeys {
    static let shared = HotKeys()
    var onCommand: ((Command) -> Void)?
    /// Why a shortcut couldn't be registered, by command.
    private(set) var problems: [Command: String] = [:]
    private var refs: [Command: EventHotKeyRef] = [:]
    private var handler: EventHandlerRef?
    private static let signature: OSType = 0x4541_5253 // "EARS"

    func combo(for command: Command) -> KeyCombo? {
        guard let data = UserDefaults.standard.data(forKey: "Shortcut.\(command.rawValue)") else { return nil }
        return try? JSONDecoder().decode(KeyCombo.self, from: data)
    }

    func set(_ combo: KeyCombo?, for command: Command) {
        if let combo, let data = try? JSONEncoder().encode(combo) {
            // One shortcut, one command: taking it from another command clears it there.
            for other in Command.allCases where other != command && self.combo(for: other) == combo {
                UserDefaults.standard.removeObject(forKey: "Shortcut.\(other.rawValue)")
                register(other)
            }
            UserDefaults.standard.set(data, forKey: "Shortcut.\(command.rawValue)")
        } else {
            UserDefaults.standard.removeObject(forKey: "Shortcut.\(command.rawValue)")
        }
        register(command)
    }

    func registerAll() {
        installHandler()
        Command.allCases.forEach(register)
    }

    /// While a shortcut is being recorded, none is active, so pressing one already set is recorded, not run.
    func suspend() { Command.allCases.forEach(unregister) }

    private func register(_ command: Command) {
        unregister(command)
        problems[command] = nil
        guard let combo = combo(for: command) else { return }
        var ref: EventHotKeyRef?
        let id = EventHotKeyID(signature: Self.signature, id: UInt32(Command.allCases.firstIndex(of: command)!))
        let status = RegisterEventHotKey(combo.keyCode, combo.modifiers, id, GetEventDispatcherTarget(), 0, &ref)
        if status == noErr, let ref {
            refs[command] = ref
        } else {
            problems[command] = status == eventHotKeyExistsErr
                ? "Another app already uses \(combo.display)." : "\(combo.display) couldn't be set (error \(status))."
        }
    }

    private func unregister(_ command: Command) {
        if let ref = refs.removeValue(forKey: command) { UnregisterEventHotKey(ref) }
    }

    private func installHandler() {
        guard handler == nil else { return }
        var spec = EventTypeSpec(eventClass: OSType(kEventClassKeyboard), eventKind: UInt32(kEventHotKeyPressed))
        InstallEventHandler(GetEventDispatcherTarget(), { _, event, _ -> OSStatus in
            var id = EventHotKeyID()
            GetEventParameter(event, EventParamName(kEventParamDirectObject), EventParamType(typeEventHotKeyID), nil,
                              MemoryLayout<EventHotKeyID>.size, nil, &id)
            let index = Int(id.id)
            // Hot key events arrive on the main thread.
            MainActor.assumeIsolated {
                if id.signature == HotKeys.signature, Command.allCases.indices.contains(index) {
                    HotKeys.shared.onCommand?(Command.allCases[index])
                }
            }
            return noErr
        }, 1, &spec, nil, &handler)
    }
}

/// Click, then press a shortcut: it needs ⌘, ⌥ or ⌃ (or is an F-key). Esc cancels; Delete clears it.
final class ShortcutField: NSButton {
    var onChange: ((KeyCombo?) -> Void)?
    var combo: KeyCombo? { didSet { refresh() } }
    private var recording = false { didSet { refresh() } }

    init(combo: KeyCombo?) {
        self.combo = combo
        super.init(frame: .zero)
        bezelStyle = .rounded
        setButtonType(.momentaryPushIn)
        target = self
        action = #selector(begin)
        refresh()
        widthAnchor.constraint(greaterThanOrEqualToConstant: 150).isActive = true
    }

    required init?(coder: NSCoder) { fatalError() }

    override var acceptsFirstResponder: Bool { true }

    @objc private func begin() {
        recording = true
        window?.makeFirstResponder(self)
        MainActor.assumeIsolated { HotKeys.shared.suspend() }
    }

    private func end() {
        recording = false
        MainActor.assumeIsolated { HotKeys.shared.registerAll() }
    }

    override func resignFirstResponder() -> Bool {
        if recording { end() }
        return super.resignFirstResponder()
    }

    override func keyDown(with event: NSEvent) {
        guard recording else { return super.keyDown(with: event) }
        let code = Int(event.keyCode)
        let flags = event.modifierFlags.intersection([.command, .option, .control, .shift])
        if code == kVK_Escape && flags.isEmpty { return end() }
        if (code == kVK_Delete || code == kVK_ForwardDelete) && flags.isEmpty {
            combo = nil
            onChange?(nil)
            return end()
        }
        let fKey = Self.fKeys[code] != nil
        guard fKey || !flags.intersection([.command, .option, .control]).isEmpty else {
            NSSound.beep()
            return
        }
        let new = KeyCombo(keyCode: UInt32(code), modifiers: Self.carbon(flags), display: Self.symbols(flags) + Self.name(event))
        combo = new
        onChange?(new)
        end()
    }

    override func performKeyEquivalent(with event: NSEvent) -> Bool {
        // ⌘-shortcuts arrive here rather than in keyDown while recording.
        guard recording, event.type == .keyDown else { return super.performKeyEquivalent(with: event) }
        keyDown(with: event)
        return true
    }

    private func refresh() {
        title = recording ? "Press a shortcut…" : (combo?.display ?? "Record Shortcut")
    }

    private static func carbon(_ f: NSEvent.ModifierFlags) -> UInt32 {
        var m: UInt32 = 0
        if f.contains(.command) { m |= UInt32(cmdKey) }
        if f.contains(.option) { m |= UInt32(optionKey) }
        if f.contains(.control) { m |= UInt32(controlKey) }
        if f.contains(.shift) { m |= UInt32(shiftKey) }
        return m
    }

    private static func symbols(_ f: NSEvent.ModifierFlags) -> String {
        (f.contains(.control) ? "⌃" : "") + (f.contains(.option) ? "⌥" : "") + (f.contains(.shift) ? "⇧" : "") + (f.contains(.command) ? "⌘" : "")
    }

    private static let fKeys: [Int: String] = [
        kVK_F1: "F1", kVK_F2: "F2", kVK_F3: "F3", kVK_F4: "F4", kVK_F5: "F5", kVK_F6: "F6", kVK_F7: "F7", kVK_F8: "F8",
        kVK_F9: "F9", kVK_F10: "F10", kVK_F11: "F11", kVK_F12: "F12", kVK_F13: "F13", kVK_F14: "F14", kVK_F15: "F15",
        kVK_F16: "F16", kVK_F17: "F17", kVK_F18: "F18", kVK_F19: "F19", kVK_F20: "F20",
    ]

    private static let named: [Int: String] = [
        kVK_Space: "Space", kVK_Return: "↩", kVK_Tab: "⇥", kVK_LeftArrow: "←", kVK_RightArrow: "→",
        kVK_UpArrow: "↑", kVK_DownArrow: "↓", kVK_Home: "↖", kVK_End: "↘", kVK_PageUp: "⇞", kVK_PageDown: "⇟",
    ]

    private static func name(_ event: NSEvent) -> String {
        let code = Int(event.keyCode)
        if let f = fKeys[code] ?? named[code] { return f }
        return (event.charactersIgnoringModifiers ?? "?").uppercased()
    }
}
