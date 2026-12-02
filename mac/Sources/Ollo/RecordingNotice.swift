import AppKit

/// Before the first recording, once: what recording a call means for the other people on it. Shown when the page
/// first asks for the microphone (or this Mac's sound), and remembered once it's been read.
enum RecordingNotice {
    static let key = "RecordingNoticeSeen"
    static let title = "Before you record"
    static let text = """
    Tell the people on the call that you're recording. Recording a call may need everyone's consent, depending on \
    where you are and where they are.

    “Everything this Mac plays” records all the sound this Mac plays while you record: the call, and any other app, \
    video or alert sound too.
    """

    /// Whether recording may go ahead: asks with `ask` the first time, and remembers a yes. A Cancel stops this
    /// recording, and the notice comes back next time.
    static func allow(in defaults: UserDefaults = .standard, ask: () -> Bool) -> Bool {
        if defaults.bool(forKey: key) { return true }
        guard ask() else { return false }
        defaults.set(true, forKey: key)
        return true
    }

    /// The notice itself: true for Record, false for Cancel.
    @MainActor
    static func show() -> Bool {
        let alert = NSAlert()
        alert.messageText = title
        alert.informativeText = text
        alert.addButton(withTitle: "Record")
        alert.addButton(withTitle: "Cancel")
        NSApp.activate()
        return alert.runModal() == .alertFirstButtonReturn
    }
}
