import AppKit

/// Keys made fresh on this Mac because the command source has no commands yet: shown once, with a Copy button each
/// and an example command per password manager, so they can be saved there and the commands set in Settings →
/// General. Ollo uses them until it quits; it never writes them anywhere itself.
@MainActor
enum FreshKeysSheet {
    static func show(_ keys: [KeyName: String]) {
        let alert = NSAlert()
        alert.messageText = "Save these keys in your password manager"
        alert.informativeText = """
        Ollo reads its keys with commands you set, and none is set yet, so it made new keys for this Mac. It uses \
        them until it quits and never stores them. Save them in your password manager, then set the commands in \
        Settings → General (Test checks each one). They're shown only now.
        """
        var rows: [NSView] = []
        for name in [KeyName.user, .sync] {
            guard let key = keys[name] else { continue }
            rows.append(keyRow(name, key))
            rows.append(examples(name))
        }
        let box = NSStackView(views: rows)
        box.orientation = .vertical
        box.alignment = .leading
        box.spacing = 8
        box.layoutSubtreeIfNeeded()
        box.frame = NSRect(origin: .zero, size: box.fittingSize)
        alert.accessoryView = box
        alert.addButton(withTitle: "Done")
        NSApp.activate()
        alert.runModal()
    }

    private static func keyRow(_ name: KeyName, _ key: String) -> NSView {
        let label = NSTextField(labelWithString: name == .user ? "User key" : "Sync key")
        label.font = .boldSystemFont(ofSize: NSFont.systemFontSize)
        label.widthAnchor.constraint(equalToConstant: 70).isActive = true
        let value = NSTextField(labelWithString: key)
        value.font = .monospacedSystemFont(ofSize: NSFont.systemFontSize, weight: .regular)
        value.isSelectable = true
        let row = NSStackView(views: [label, value, CopyButton(key)])
        row.orientation = .horizontal
        row.alignment = .firstBaseline
        return row
    }

    private static func examples(_ name: KeyName) -> NSView {
        let lines = KeyCommand.examples(name).map { "\($0.manager): \($0.command)" }.joined(separator: "\n")
        let text = NSTextField(wrappingLabelWithString: "Its command, for example:\n" + lines)
        text.font = .monospacedSystemFont(ofSize: NSFont.smallSystemFontSize, weight: .regular)
        text.textColor = .secondaryLabelColor
        text.isSelectable = true
        text.preferredMaxLayoutWidth = 520
        return text
    }

    /// Copies its text to the clipboard.
    private final class CopyButton: NSButton {
        private var text = ""

        convenience init(_ text: String) {
            self.init(title: "Copy", target: nil, action: nil)
            self.text = text
            bezelStyle = .rounded
            target = self
            action = #selector(copyText)
        }

        @objc private func copyText() {
            FreshKeysSheet.copy(text, to: .general)
            title = "Copied"
        }
    }

    /// Copies a key, marked as a secret not to keep (nspasteboard.org): clipboard managers and history skip it.
    static func copy(_ text: String, to board: NSPasteboard) {
        let concealed = NSPasteboard.PasteboardType("org.nspasteboard.ConcealedType")
        let transient = NSPasteboard.PasteboardType("org.nspasteboard.TransientType")
        board.clearContents()
        board.declareTypes([.string, concealed, transient], owner: nil)
        board.setString(text, forType: .string)
        board.setString("", forType: concealed)
        board.setString("", forType: transient)
    }
}
