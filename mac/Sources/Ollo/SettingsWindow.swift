import AppKit
import ServiceManagement

/// Settings (⌘,): where Ollo runs, the summaries' model server, the global shortcuts, and opening at login.
@MainActor
final class SettingsWindow: NSObject, NSWindowDelegate, NSTextFieldDelegate {
    /// The app applies a change of where Ollo runs (and restarts the server after a model change).
    var onModeChange: ((Mode) -> Void)?
    var onRestartServer: (() -> Void)?

    private var window: NSWindow?
    private var problemLabels: [Command: NSTextField] = [:]
    private let modelURL = NSTextField()
    private let model = NSTextField()
    private let modePopup = NSPopUpButton()
    private let serverLabel = NSTextField(labelWithString: "")
    private let login = NSButton(checkboxWithTitle: "Open Ollo at login", target: nil, action: nil)
    private let restart = NSButton(title: "Restart Server", target: nil, action: nil)

    func show() {
        if window == nil { build() }
        refresh()
        NSApp.activate()
        window?.makeKeyAndOrderFront(nil)
    }

    private func build() {
        let stack = NSStackView()
        stack.orientation = .vertical
        stack.alignment = .leading
        stack.spacing = 10
        stack.edgeInsets = NSEdgeInsets(top: 20, left: 24, bottom: 20, right: 24)

        // Where Ollo runs
        stack.addArrangedSubview(heading("Ollo runs on"))
        modePopup.addItems(withTitles: ["This Mac", "A server on your tailnet"])
        modePopup.target = self
        modePopup.action = #selector(modeChanged)
        serverLabel.textColor = .secondaryLabelColor
        stack.addArrangedSubview(row(modePopup, serverLabel))

        // Summaries
        stack.addArrangedSubview(heading("Summaries and Ask, on this Mac"))
        for (field, placeholder) in [(modelURL, "http://localhost:1234/v1"), (model, "qwen3.6-35b-a3b")] {
            field.placeholderString = placeholder
            field.delegate = self
            field.widthAnchor.constraint(equalToConstant: 300).isActive = true
        }
        stack.addArrangedSubview(labeled("Model server", modelURL))
        stack.addArrangedSubview(labeled("Model", model))
        stack.addArrangedSubview(note("Any OpenAI-compatible server: LM Studio (localhost:1234/v1), Ollama (localhost:11434/v1), llama-server. Empty means LM Studio's address and the server's default model."))
        restart.target = self
        restart.action = #selector(restartServer)
        stack.addArrangedSubview(restart)

        // Shortcuts
        stack.addArrangedSubview(heading("Shortcuts, from any app"))
        let grid = NSGridView()
        grid.rowSpacing = 6
        grid.columnSpacing = 12
        for command in Command.allCases {
            let field = ShortcutField(combo: HotKeys.shared.combo(for: command))
            let problem = NSTextField(labelWithString: "")
            problem.textColor = .systemRed
            problem.font = .systemFont(ofSize: NSFont.smallSystemFontSize)
            problemLabels[command] = problem
            field.onChange = { [weak self] combo in
                HotKeys.shared.set(combo, for: command)
                self?.refresh()
            }
            grid.addRow(with: [NSTextField(labelWithString: command.title), field, problem])
        }
        stack.addArrangedSubview(grid)
        stack.addArrangedSubview(note("None is set until you set it, so nothing clashes with Raycast, Alfred or macOS. Click a button, then press the keys; Delete clears one, Esc cancels. Or skip these and use links: a Raycast Quicklink (or a Shortcut, or `open` in a script) to ollo://record, ollo://note, ollo://mute, ollo://sync, ollo://open, ollo://search or ollo://ask runs the same command."))

        // Login
        login.target = self
        login.action = #selector(toggleLogin)
        stack.addArrangedSubview(login)

        let w = NSWindow(contentRect: NSRect(x: 0, y: 0, width: 640, height: 600), styleMask: [.titled, .closable], backing: .buffered, defer: false)
        w.title = "Ollo Settings"
        w.isReleasedWhenClosed = false
        w.delegate = self
        w.contentView = stack
        w.center()
        window = w
    }

    private func refresh() {
        modePopup.selectItem(at: Config.mode == .remote ? 1 : 0)
        serverLabel.stringValue = Config.mode == .remote ? (Config.serverURL?.host ?? "") : "127.0.0.1:\(Config.localPort)"
        modelURL.stringValue = Config.modelURL ?? ""
        model.stringValue = Config.model ?? ""
        let local = Config.mode != .remote
        [modelURL, model].forEach { $0.isEnabled = local }
        restart.isEnabled = local
        login.state = SMAppService.mainApp.status == .enabled ? .on : .off
        for command in Command.allCases { problemLabels[command]?.stringValue = HotKeys.shared.problems[command] ?? "" }
    }

    @objc private func modeChanged() {
        let wanted: Mode = modePopup.indexOfSelectedItem == 1 ? .remote : .local
        // Choosing "a server" always asks which one, so it is also how to change the server.
        if wanted == .remote, Config.askForServer() == nil { return refresh() }
        guard wanted == .remote || wanted != Config.mode else { return refresh() }
        onModeChange?(wanted)
        refresh()
    }

    func controlTextDidEndEditing(_ obj: Notification) {
        Config.modelURL = modelURL.stringValue.trimmingCharacters(in: .whitespaces)
        Config.model = model.stringValue.trimmingCharacters(in: .whitespaces)
    }

    @objc private func restartServer() {
        controlTextDidEndEditing(Notification(name: NSControl.textDidEndEditingNotification))
        onRestartServer?()
    }

    @objc private func toggleLogin() {
        let service = SMAppService.mainApp
        do {
            if service.status == .enabled { try service.unregister() } else { try service.register() }
        } catch {
            NSAlert(error: error).runModal()
        }
        if service.status == .requiresApproval { SMAppService.openSystemSettingsLoginItems() }
        refresh()
    }

    // MARK: Layout

    private func heading(_ text: String) -> NSTextField {
        let label = NSTextField(labelWithString: text)
        label.font = .boldSystemFont(ofSize: NSFont.systemFontSize)
        return label
    }

    private func note(_ text: String) -> NSTextField {
        let label = NSTextField(wrappingLabelWithString: text)
        label.textColor = .secondaryLabelColor
        label.font = .systemFont(ofSize: NSFont.smallSystemFontSize)
        label.preferredMaxLayoutWidth = 590
        label.isSelectable = true
        return label
    }

    private func labeled(_ text: String, _ view: NSView) -> NSStackView {
        let label = NSTextField(labelWithString: text)
        label.widthAnchor.constraint(equalToConstant: 100).isActive = true
        return row(label, view)
    }

    private func row(_ views: NSView...) -> NSStackView {
        let r = NSStackView(views: views)
        r.orientation = .horizontal
        r.spacing = 8
        return r
    }
}
