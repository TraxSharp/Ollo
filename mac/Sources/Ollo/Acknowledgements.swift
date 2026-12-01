import AppKit

/// Ollo's own license and the notices of everything it bundles (the .NET runtime, the server's packages, the
/// page's, the speech tools), from THIRD_PARTY_NOTICES.md and LICENSE in the app's Resources, in a window of their own.
@MainActor
final class Acknowledgements {
    private var window: NSWindow?

    func show() {
        if window == nil { window = Self.makeWindow(Self.text(in: Bundle.main.resourceURL ?? Bundle.main.bundleURL)) }
        NSApp.activate()
        window?.makeKeyAndOrderFront(nil)
    }

    /// The license, then the notices. A build without them (a development build) says where they are.
    nonisolated static func text(in folder: URL) -> String {
        let read = { (name: String) in try? String(contentsOf: folder.appendingPathComponent(name), encoding: .utf8) }
        let parts = [read("LICENSE"), read("THIRD_PARTY_NOTICES.md")].compactMap { $0 }
        guard !parts.isEmpty else {
            return "This build of Ollo doesn't include its license and notices. They are in its repository: https://github.com/TraxSharp/Ollo (LICENSE and THIRD_PARTY_NOTICES.md)."
        }
        return parts.joined(separator: "\n\n" + String(repeating: "—", count: 40) + "\n\n")
    }

    private static func makeWindow(_ text: String) -> NSWindow {
        let window = NSWindow(contentRect: NSRect(x: 0, y: 0, width: 720, height: 560),
                              styleMask: [.titled, .closable, .resizable, .miniaturizable], backing: .buffered, defer: false)
        window.title = "Acknowledgements"
        window.isReleasedWhenClosed = false
        let scroll = NSTextView.scrollableTextView()
        let view = scroll.documentView as! NSTextView
        view.isEditable = false
        view.font = .monospacedSystemFont(ofSize: 11, weight: .regular)
        view.textContainerInset = NSSize(width: 12, height: 12)
        view.string = text
        window.contentView = scroll
        window.center()
        return window
    }
}
