import AppKit
import ServiceManagement

/// Settings (⌘,), in four tabs: General (where Ollo runs, opening at login), AI Models (finding and fixing the AI
/// app that writes summaries), Shortcuts, and Storage (what Ollo keeps on this Mac, deleting it, Uninstall).
@MainActor
final class SettingsWindow: NSObject, NSWindowDelegate {
    enum Tab: Int { case general, models, shortcuts, storage }

    /// The app applies a change of where Ollo runs, restarts its server (after a model change), or stops it (before
    /// deleting what it uses).
    var onModeChange: ((Mode) -> Void)?
    var onRestartServer: (() -> Void)?
    var stopServer: (() async -> Void)?
    /// Offers every note in the vault to Ollo again, to bring back the meetings it doesn't have.
    var onImportNotes: (() -> Void)?
    /// Opens a place in the main window (the setup checklist, the word corrections).
    var onOpen: ((PagePlace) -> Void)?

    private var window: NSWindow?
    private var tabs: NSTabViewController?
    private let general = GeneralPane()
    private let models = ModelsPane()
    private let shortcuts = ShortcutsPane()
    private let storage = StoragePane()

    func show(_ tab: Tab? = nil) {
        if window == nil { build() }
        if let tab { tabs?.selectedTabViewItemIndex = tab.rawValue }
        refresh()
        NSApp.activate()
        window?.makeKeyAndOrderFront(nil)
    }

    private func build() {
        general.onModeChange = { [weak self] in self?.onModeChange?($0) }
        general.onRestartServer = { [weak self] in self?.onRestartServer?() }
        general.onOpen = { [weak self] in self?.onOpen?($0) }
        models.onApply = { [weak self] in self?.onRestartServer?() }
        storage.stopServer = { [weak self] in await self?.stopServer?() }
        storage.onRestartServer = { [weak self] in self?.onRestartServer?() }
        storage.onImportNotes = { [weak self] in self?.onImportNotes?() }

        let controller = NSTabViewController()
        controller.tabStyle = .toolbar
        for (pane, title, symbol) in [(general as NSViewController, "General", "gearshape"), (models, "AI Models", "sparkles"),
                                      (shortcuts, "Shortcuts", "keyboard"), (storage, "Storage", "internaldrive")] {
            let item = NSTabViewItem(viewController: pane)
            item.label = title
            item.image = NSImage(systemSymbolName: symbol, accessibilityDescription: title)
            controller.addTabViewItem(item)
        }
        let w = NSWindow(contentViewController: controller)
        w.styleMask = [.titled, .closable]
        w.title = "Ollo Settings"
        w.isReleasedWhenClosed = false
        w.delegate = self
        w.center()
        tabs = controller
        window = w
    }

    private func refresh() {
        general.refresh()
        models.refresh()
        shortcuts.refresh()
        storage.refresh()
    }
}

// MARK: - Layout helpers

@MainActor
private enum UI {
    static let width: CGFloat = 600

    /// A tab's whole page.
    static func page(_ views: [NSView]) -> NSStackView {
        let s = stack(views)
        s.spacing = 12
        s.edgeInsets = NSEdgeInsets(top: 20, left: 24, bottom: 22, right: 24)
        s.widthAnchor.constraint(equalToConstant: width + 48).isActive = true
        return s
    }

    static func stack(_ views: [NSView], spacing: CGFloat = 10) -> NSStackView {
        let s = NSStackView(views: views)
        s.orientation = .vertical
        s.alignment = .leading
        s.spacing = spacing
        return s
    }

    static func heading(_ text: String) -> NSTextField {
        let label = NSTextField(labelWithString: text)
        label.font = .boldSystemFont(ofSize: NSFont.systemFontSize)
        return label
    }

    static func note(_ text: String, width: CGFloat = UI.width) -> NSTextField {
        let label = NSTextField(wrappingLabelWithString: text)
        label.textColor = .secondaryLabelColor
        label.font = .systemFont(ofSize: NSFont.smallSystemFontSize)
        label.preferredMaxLayoutWidth = width
        label.isSelectable = true
        return label
    }

    static func wrapping(_ text: String = "", width: CGFloat = UI.width) -> NSTextField {
        let label = NSTextField(wrappingLabelWithString: text)
        label.preferredMaxLayoutWidth = width
        label.isSelectable = true
        return label
    }

    static func row(_ views: [NSView], spacing: CGFloat = 8) -> NSStackView {
        let r = NSStackView(views: views)
        r.orientation = .horizontal
        r.alignment = .firstBaseline
        r.spacing = spacing
        return r
    }

    static func labeled(_ text: String, _ view: NSView, labelWidth: CGFloat = 130) -> NSStackView {
        let label = NSTextField(labelWithString: text)
        label.alignment = .right
        label.widthAnchor.constraint(equalToConstant: labelWidth).isActive = true
        return row([label, view])
    }

    static func button(_ title: String, _ target: AnyObject, _ action: Selector) -> NSButton {
        let b = NSButton(title: title, target: target, action: action)
        b.bezelStyle = .rounded
        return b
    }

    static func separator() -> NSBox {
        let box = NSBox()
        box.boxType = .separator
        box.widthAnchor.constraint(equalToConstant: width).isActive = true
        return box
    }

    static func confirm(_ title: String, _ text: String, button: String, destructive: Bool = true, accessory: NSView? = nil) -> Bool {
        let alert = NSAlert()
        alert.messageText = title
        alert.informativeText = text
        alert.alertStyle = destructive ? .critical : .informational
        let ok = alert.addButton(withTitle: button)
        ok.hasDestructiveAction = destructive
        alert.addButton(withTitle: "Cancel")
        alert.accessoryView = accessory
        NSApp.activate()
        return alert.runModal() == .alertFirstButtonReturn
    }

    static func tell(_ title: String, _ text: String) {
        let alert = NSAlert()
        alert.messageText = title
        alert.informativeText = text
        alert.runModal()
    }
}

// MARK: - General

@MainActor
private final class GeneralPane: NSViewController {
    var onModeChange: ((Mode) -> Void)?
    var onRestartServer: (() -> Void)?
    var onOpen: ((PagePlace) -> Void)?

    private let modePopup = NSPopUpButton()
    private let modeNote = UI.note("")
    private let port = NSTextField()
    private let login = NSButton(checkboxWithTitle: "Open Ollo when I log in (in the menu bar)", target: nil, action: nil)
    private let keys = UI.note("")

    override func loadView() {
        modePopup.addItems(withTitles: ["This Mac", "A server on my Tailscale network"])
        modePopup.target = self
        modePopup.action = #selector(modeChanged)
        port.placeholderString = "5410"
        port.widthAnchor.constraint(equalToConstant: 70).isActive = true
        port.target = self
        port.action = #selector(portChanged)
        login.target = self
        login.action = #selector(toggleLogin)
        let portLine = UI.labeled("Port on this Mac", UI.row([port, UI.note("Change only if another app already uses it.", width: 360)]))
        view = UI.page([
            UI.heading("Where Ollo runs"),
            UI.labeled("Ollo runs on", modePopup),
            modeNote,
            portLine,
            UI.separator(),
            UI.heading("Starting up"),
            login,
            UI.separator(),
            UI.heading("Keys"),
            keys,
            UI.separator(),
            UI.heading("In the Ollo window"),
            UI.note("Words Ollo keeps hearing wrong are fixed in every transcript; the checklist walks through setting up again."),
            UI.row([
                ClosureButton(title: "Word Corrections…") { [weak self] in self?.onOpen?(.corrections) },
                ClosureButton(title: "Show the Setup Checklist") { [weak self] in self?.onOpen?(.setup) },
            ]),
        ])
    }

    func refresh() {
        _ = view
        let local = Config.mode != .remote
        modePopup.selectItem(at: local ? 0 : 1)
        modeNote.stringValue = local
            ? "Recordings are transcribed and summarized on this Mac. Nothing leaves it, apart from your notes if you connect them to GitHub."
            : "Ollo shows the meetings on \(Config.serverURL?.host ?? "your server"). Choose “A server…” again to change which one."
        port.stringValue = "\(Config.localPort)"
        port.isEnabled = local
        login.state = SMAppService.mainApp.status == .enabled ? .on : .off
        keys.stringValue = """
        Ollo reads its two keys from 1Password each time it starts, and never saves them anywhere else:
          • “\(OnePassword.itemName(Config.userKeyRef))” (\(Config.userKeyRef)) opens Ollo.
          • “\(OnePassword.itemName(Config.syncKeyRef))” (\(Config.syncKeyRef)) lets the background sync send recordings and notes.
        """
    }

    @objc private func modeChanged() {
        let wanted: Mode = modePopup.indexOfSelectedItem == 1 ? .remote : .local
        // Choosing "a server" always asks which one, so it is also how to change the server.
        if wanted == .remote, Config.askForServer() == nil { return refresh() }
        guard wanted == .remote || wanted != Config.mode else { return refresh() }
        onModeChange?(wanted)
        refresh()
    }

    @objc private func portChanged() {
        guard let n = Int(port.stringValue.trimmingCharacters(in: .whitespaces)), (1024...65535).contains(n) else {
            UI.tell("That port can't be used", "Use a number from 1024 to 65535, such as 5410.")
            return refresh()
        }
        guard n != Config.localPort else { return }
        Config.localPort = n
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
}

// MARK: - AI Models

/// Finds the AI app (LM Studio or Ollama), says in plain words what's missing, and offers the button that fixes it.
@MainActor
private final class ModelsPane: NSViewController {
    var onApply: (() -> Void)?

    private let statusIcon = NSImageView()
    private let statusTitle = NSTextField(labelWithString: "")
    private let statusText = UI.wrapping("", width: UI.width - 40)
    private let fixes = NSStackView()
    private let appPopup = NSPopUpButton()
    private let address = NSTextField()
    private let addressRow = NSStackView()
    private let modelPopup = NSPopUpButton()
    private let embedPopup = NSPopUpButton()
    private let decision = NSTextField()
    private let apply = NSButton()
    private let spinner = NSProgressIndicator()
    private var found: AIStatus?
    private var checking: Task<Void, Never>?

    override func loadView() {
        statusIcon.symbolConfiguration = .init(pointSize: 22, weight: .regular)
        statusTitle.font = .boldSystemFont(ofSize: 14)
        fixes.orientation = .horizontal
        fixes.spacing = 8
        spinner.style = .spinning
        spinner.controlSize = .small
        spinner.isDisplayedWhenStopped = false

        appPopup.addItems(withTitles: AIApp.allCases.map(\.name) + ["Another app (an address)…"])
        appPopup.target = self
        appPopup.action = #selector(appChanged)
        address.placeholderString = "http://127.0.0.1:8080/v1"
        address.widthAnchor.constraint(equalToConstant: 300).isActive = true
        address.target = self
        address.action = #selector(check)
        for popup in [modelPopup, embedPopup] {
            popup.widthAnchor.constraint(greaterThanOrEqualToConstant: 300).isActive = true
            popup.target = self
            popup.action = #selector(choiceChanged)
        }
        decision.placeholderString = "only with llama-server, such as nimble-9b-v3"
        decision.widthAnchor.constraint(equalToConstant: 300).isActive = true
        apply.title = "Use These Settings"
        apply.bezelStyle = .rounded
        apply.keyEquivalent = "\r"
        apply.target = self
        apply.action = #selector(applyChanges)

        let statusBox = NSStackView(views: [statusIcon, UI.stack([statusTitle, statusText, fixes], spacing: 6)])
        statusBox.orientation = .horizontal
        statusBox.alignment = .top
        (statusBox.arrangedSubviews[1] as? NSStackView)?.widthAnchor.constraint(equalToConstant: UI.width - 40).isActive = true

        addressRow.addArrangedSubview(UI.labeled("Address", address))
        let advanced = NSStackView(views: [UI.labeled("Double-checks", decision),
                                           UI.note("Optional and advanced: a small decision model that double-checks each summary against the transcript. It needs llama-server; LM Studio and Ollama can't run it. Leave empty.", width: UI.width - 140)])
        advanced.orientation = .vertical
        advanced.alignment = .leading

        view = UI.page([
            UI.note("Ollo transcribes meetings itself. To summarize them and answer questions about them, it uses a free AI app on this Mac. Your meetings never leave this Mac."),
            statusBox,
            UI.separator(),
            UI.labeled("AI app", UI.row([appPopup, UI.button("Check Again", self, #selector(check)), spinner])),
            addressRow,
            UI.labeled("Model", modelPopup),
            UI.labeled("Search by meaning", embedPopup),
            UI.note("Optional: an embedding model lets search and Ask find meetings by what they mean, not only the words used. LM Studio comes with one (nomic embed text).", width: UI.width - 140),
            advanced,
            UI.row([apply]),
        ])
    }

    func refresh() {
        _ = view
        let local = Config.mode != .remote
        view.subviews.forEach { setEnabled($0, local) }
        guard local else {
            show(icon: "info.circle", tint: .secondaryLabelColor, title: "Set on your server",
                 text: "Ollo runs on \(Config.serverURL?.host ?? "a server"), so its AI models are set there (server.env).")
            return
        }
        let app = AIApp.from(base: Config.modelURL ?? AIApp.lmStudio.base)
        if let app, Config.modelURL == nil || Config.modelURL == app.base {
            appPopup.selectItem(at: AIApp.allCases.firstIndex(of: app)!)
        } else {
            appPopup.selectItem(at: AIApp.allCases.count)
            address.stringValue = Config.modelURL ?? ""
        }
        decision.stringValue = Config.decisionModel ?? ""
        check()
    }

    private func setEnabled(_ view: NSView, _ on: Bool) {
        if let control = view as? NSControl, !(control is NSTextField && !(control as! NSTextField).isEditable) { control.isEnabled = on }
        view.subviews.forEach { setEnabled($0, on) }
    }

    private var selectedApp: AIApp? {
        appPopup.indexOfSelectedItem < AIApp.allCases.count ? AIApp.allCases[appPopup.indexOfSelectedItem] : nil
    }

    private var selectedBase: String {
        selectedApp?.base ?? address.stringValue.trimmingCharacters(in: .whitespaces)
    }

    @objc private func appChanged() {
        addressRow.isHidden = selectedApp != nil
        check()
    }

    @objc func check() {
        addressRow.isHidden = selectedApp != nil
        checking?.cancel()
        spinner.startAnimation(nil)
        let base = selectedBase
        checking = Task {
            let status = base.isEmpty ? AIStatus(base: base, models: nil) : await AIModels.status(base)
            guard !Task.isCancelled else { return }
            spinner.stopAnimation(nil)
            found = status
            fill(status)
        }
    }

    private func fill(_ status: AIStatus) {
        modelPopup.removeAllItems()
        embedPopup.removeAllItems()
        embedPopup.addItem(withTitle: "None")
        embedPopup.lastItem?.representedObject = ""
        let current = Config.modelURL == nil || Config.modelURL == status.base
        for m in status.chat {
            modelPopup.addItem(withTitle: m.id + (m.loaded == true ? "  (loaded)" : "") + (AIModels.isPreferred(m.id) ? "  · suggested" : ""))
            modelPopup.lastItem?.representedObject = m.id
        }
        for m in status.embeddings {
            embedPopup.addItem(withTitle: m.id)
            embedPopup.lastItem?.representedObject = m.id
        }
        // What Settings has, if it is listed; else the best guess.
        if current, let saved = Config.model, let i = status.chat.firstIndex(where: { $0.id == saved }) {
            modelPopup.selectItem(at: i)
        } else if let pick = AIModels.pick(status.chat), let i = status.chat.firstIndex(of: pick) {
            modelPopup.selectItem(at: i)
        }
        // The saved one; or, before one was ever chosen (or for another app), the first it has; "None" stays "None".
        if current, let saved = Config.embeddingModel, let i = status.embeddings.firstIndex(where: { $0.id == saved }) {
            embedPopup.selectItem(at: i + 1)
        } else if (!current || UserDefaults.standard.object(forKey: "EmbeddingModel") == nil), !status.embeddings.isEmpty {
            embedPopup.selectItem(at: 1)
        }
        modelPopup.isEnabled = !status.chat.isEmpty
        embedPopup.isEnabled = !status.embeddings.isEmpty
        if status.chat.isEmpty { modelPopup.addItem(withTitle: "No models yet") }
        explain(status)
    }

    @objc private func choiceChanged() {
        if let found { explain(found) }
    }

    private var chosenModel: AIModel? {
        guard let id = modelPopup.selectedItem?.representedObject as? String else { return nil }
        return found?.chat.first { $0.id == id }
    }

    /// The status box: what's working, what isn't, and the buttons that fix it.
    private func explain(_ status: AIStatus) {
        fixes.arrangedSubviews.forEach { $0.removeFromSuperview() }
        let app = selectedApp
        let suggestion = AIModels.suggestion
        guard status.answering else {
            if let app, app.installedAt == nil {
                show(icon: "arrow.down.circle", tint: .systemOrange, title: "\(app.name) isn't installed",
                     text: "\(app.name) is a free app that runs AI models on your Mac. Install it, open it, and download a model; for this Mac, \(suggestion.name): \(suggestion.why). Then come back here and choose Check Again.")
                fix("Get \(app.name)", primary: true) { NSWorkspace.shared.open(app.download) }
                if app == .lmStudio { fix("Use Ollama Instead") { [weak self] in self?.pick(.ollama) } }
            } else if let app {
                show(icon: "exclamationmark.circle", tint: .systemOrange, title: "\(app.name) isn't answering",
                     text: app == .lmStudio
                        ? "Open LM Studio and turn on its local server (the Developer tab → Status: Running), or let Ollo start it."
                        : "Open Ollama: it answers as soon as it is running (its icon in the menu bar).")
                if app == .lmStudio, AIModels.lms != nil {
                    fix("Start LM Studio's Server", primary: true) { [weak self] in self?.runLMS(["server", "start"], doing: "Starting LM Studio's server…") }
                }
                fix("Open \(app.name)", primary: app != .lmStudio || AIModels.lms == nil) {
                    if let url = app.installedAt { NSWorkspace.shared.openApplication(at: url, configuration: .init()) }
                }
            } else {
                show(icon: "exclamationmark.circle", tint: .systemOrange, title: "Nothing answers at that address",
                     text: "Type the address of an OpenAI-compatible server on this Mac, such as llama-server's http://127.0.0.1:8080/v1, and press Return.")
            }
            return
        }
        guard let model = chosenModel else {
            show(icon: "arrow.down.circle", tint: .systemOrange, title: "\(app?.name ?? "The AI app") has no model yet",
                 text: "Download one in \(app?.name ?? "it"). For this Mac: \(suggestion.name), \(suggestion.why)."
                    + (app == .lmStudio ? " In LM Studio, click the search icon, type “\(suggestion.name)”, and download it." : "")
                    + (app == .ollama ? " In Terminal: ollama pull qwen3:8b (or a larger model)." : ""))
            if let app, let url = app.installedAt { fix("Open \(app.name)", primary: true) { NSWorkspace.shared.openApplication(at: url, configuration: .init()) } }
            return
        }
        if model.loaded == false, app == .lmStudio {
            show(icon: "moon.circle", tint: .secondaryLabelColor, title: "Ready when needed",
                 text: "\(model.id) isn't loaded right now. LM Studio loads it on the first summary, which takes a minute; or load it now with room for long meetings.")
            if AIModels.lms != nil {
                fix("Load It Now", primary: false) { [weak self] in
                    self?.runLMS(["load", model.id, "--context-length", "\(AIModels.neededContext)", "-y"], doing: "Loading \(model.id)…")
                }
            }
            return
        }
        if let context = model.context, context < AIModels.neededContext {
            let tokens = NumberFormatter.localizedString(from: context as NSNumber, number: .decimal)
            let needed = NumberFormatter.localizedString(from: AIModels.neededContext as NSNumber, number: .decimal)
            show(icon: "exclamationmark.triangle", tint: .systemYellow, title: "Works, but long meetings get split up",
                 text: "\(model.id) is loaded with room for \(tokens) tokens, about \(max(1, (context - 6_000) * 3 / 4 / 150)) minutes of talk at a time. Ollo then summarizes longer meetings in small parts, which is slower and misses links between them. Room for \(needed) tokens fits about two hours."
                    + (app == .ollama ? " In Ollama's settings, set the context length to 32k, then restart Ollama." : ""))
            if app == .lmStudio, AIModels.lms != nil {
                fix("Reload With More Room", primary: true) { [weak self] in
                    self?.runLMS(["unload", model.id], doing: "Reloading \(model.id)…") {
                        self?.runLMS(["load", model.id, "--context-length", "\(AIModels.neededContext)", "-y"], doing: "Reloading \(model.id)…") {
                            self?.applyChanges()
                        }
                    }
                }
            }
            return
        }
        let saved = Config.model == model.id && (Config.modelURL ?? AIApp.lmStudio.base) == status.base
        show(icon: "checkmark.circle.fill", tint: .systemGreen, title: saved ? "Ready" : "Found — choose Use These Settings",
             text: "\(app?.name ?? "The AI app") answers with \(model.id)"
                + (model.context.map { ", room for \(NumberFormatter.localizedString(from: $0 as NSNumber, number: .decimal)) tokens" } ?? "")
                + ". Meetings are summarized on their own.")
    }

    private func show(icon: String, tint: NSColor, title: String, text: String) {
        statusIcon.image = NSImage(systemSymbolName: icon, accessibilityDescription: nil)
        statusIcon.contentTintColor = tint
        statusTitle.stringValue = title
        statusText.stringValue = text
    }

    private func fix(_ title: String, primary: Bool = false, _ run: @escaping () -> Void) {
        let b = ClosureButton(title: title, run: run)
        if primary { b.bezelColor = .controlAccentColor }
        fixes.addArrangedSubview(b)
    }

    private func pick(_ app: AIApp) {
        appPopup.selectItem(at: AIApp.allCases.firstIndex(of: app)!)
        appChanged()
    }

    private func runLMS(_ args: [String], doing: String, then: (() -> Void)? = nil) {
        show(icon: "hourglass", tint: .secondaryLabelColor, title: doing, text: "This can take a minute for a large model.")
        fixes.arrangedSubviews.forEach { ($0 as? NSButton)?.isEnabled = false }
        spinner.startAnimation(nil)
        Task {
            let result = await AIModels.runLMS(args)
            spinner.stopAnimation(nil)
            if !result.ok {
                show(icon: "xmark.octagon", tint: .systemRed, title: "LM Studio said no", text: result.output.isEmpty ? "lms \(args.joined(separator: " ")) failed." : result.output)
                fix("Check Again", primary: true) { self.check() }
                return
            }
            if let then { then() } else { check() }
        }
    }

    @objc private func applyChanges() {
        let base = selectedBase
        Config.modelURL = base
        Config.model = modelPopup.selectedItem?.representedObject as? String
        Config.embeddingModel = embedPopup.selectedItem?.representedObject as? String
        Config.decisionModel = decision.stringValue.trimmingCharacters(in: .whitespaces)
        onApply?()
        check()
    }
}

/// A button that runs a closure.
private final class ClosureButton: NSButton {
    private var run: (() -> Void)?

    convenience init(title: String, run: @escaping () -> Void) {
        self.init(title: title, target: nil, action: nil)
        self.run = run
        bezelStyle = .rounded
        target = self
        action = #selector(fire)
    }

    @objc private func fire() { run?() }
}

// MARK: - Shortcuts

@MainActor
private final class ShortcutsPane: NSViewController {
    private var problemLabels: [Command: NSTextField] = [:]

    override func loadView() {
        let grid = NSGridView()
        grid.rowSpacing = 8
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
            let link = NSTextField(labelWithString: "ollo://\(command.rawValue)")
            link.textColor = .tertiaryLabelColor
            link.font = .monospacedSystemFont(ofSize: NSFont.smallSystemFontSize, weight: .regular)
            link.isSelectable = true
            grid.addRow(with: [NSTextField(labelWithString: command.title), field, link, problem])
        }
        view = UI.page([
            UI.note("Shortcuts that work from any app, even with Ollo's window closed. None is set until you set one, so nothing clashes with Raycast, Alfred or macOS. Click a button, then press the keys; Delete clears it, Esc cancels."),
            grid,
            UI.separator(),
            UI.heading("Raycast, Alfred and Shortcuts"),
            UI.note("Each command also has a link: open it from a Raycast Quicklink (and give that a hotkey in Raycast), an Alfred workflow, a Shortcut, or a script (open ollo://record)."),
        ])
    }

    func refresh() {
        _ = view
        for command in Command.allCases { problemLabels[command]?.stringValue = HotKeys.shared.problems[command] ?? "" }
    }
}

// MARK: - Storage

@MainActor
private final class StoragePane: NSViewController {
    var stopServer: (() async -> Void)?
    var onRestartServer: (() -> Void)?
    var onImportNotes: (() -> Void)?

    private let speechSize = NSTextField(labelWithString: "…")
    private let meetingsSize = NSTextField(labelWithString: "…")
    private let logsSize = NSTextField(labelWithString: "…")
    private let notesSize = NSTextField(labelWithString: "…")
    private let lmSize = UI.note("")
    private var speechDelete: NSButton!

    override func loadView() {
        speechDelete = UI.button("Delete…", self, #selector(deleteSpeech))
        let grid = NSGridView()
        grid.rowSpacing = 14
        grid.columnSpacing = 12
        func add(_ title: String, _ about: String, _ size: NSTextField, _ buttons: [NSButton]) {
            let words = UI.stack([UI.heading(title), UI.note(about, width: 300)], spacing: 2)
            words.widthAnchor.constraint(equalToConstant: 300).isActive = true
            size.alignment = .right
            size.widthAnchor.constraint(equalToConstant: 70).isActive = true
            grid.addRow(with: [words, size, UI.row(buttons)])
        }
        add("Speech tools and models", "Downloaded once, to transcribe on this Mac. Re-download if transcription breaks.", speechSize,
            [UI.button("Re-download", self, #selector(redownload)), speechDelete])
        add("Meetings", "Recordings, transcripts and summaries.", meetingsSize,
            [UI.button("Show in Finder", self, #selector(showMeetings)), UI.button("Import from Notes…", self, #selector(importNotes)),
             UI.button("Delete All…", self, #selector(deleteMeetings))])
        add("Notes", "Your notes as files, for Obsidian. Yours: Ollo never deletes them.", notesSize,
            [UI.button("Show in Finder", self, #selector(showNotes)), UI.button("Open in Obsidian", self, #selector(openObsidian))])
        add("Logs", "What Ollo did, for troubleshooting.", logsSize,
            [UI.button("Show in Finder", self, #selector(showLogs)), UI.button("Clear", self, #selector(clearLogs))])
        grid.column(at: 0).xPlacement = .leading
        grid.rowAlignment = .firstBaseline

        let uninstall = UI.button("Uninstall Ollo…", self, #selector(uninstall))
        uninstall.hasDestructiveAction = true
        view = UI.page([
            grid,
            lmSize,
            UI.separator(),
            UI.heading("Uninstall"),
            UI.note("Removes Ollo, its speech tools, logs and settings from this Mac, and moves the app to the Trash. You choose whether your meetings go too. Your notes folder and the keys in 1Password stay."),
            uninstall,
        ])
    }

    func refresh() {
        _ = view
        speechDelete.isEnabled = Config.mode == .remote
        speechDelete.toolTip = Config.mode == .remote ? nil : "Ollo on this Mac needs them. Switch to a server first, or uninstall."
        Task {
            speechSize.stringValue = Storage.text(await Storage.size(Paths.stt))
            meetingsSize.stringValue = Storage.text(await Storage.size(Paths.data))
            logsSize.stringValue = Storage.text(await Storage.size(Paths.logs))
            notesSize.stringValue = Storage.text(await Storage.size(Storage.notes))
            let lm = Storage.exists(Storage.lmStudioModels) ? await Storage.size(Storage.lmStudioModels) : 0
            lmSize.stringValue = lm > 0 ? "LM Studio's own models use another \(Storage.text(lm)). Remove those in LM Studio (My Models) if you want the space back." : ""
        }
    }

    @objc private func redownload() {
        guard UI.confirm("Download the speech tools again?", "Ollo stops for a moment, downloads about 700 MB, checks every file, and starts again. Your meetings aren't touched.", button: "Download Again", destructive: false) else { return }
        Task {
            await stopServer?()
            Storage.remove(Paths.stt)
            refresh()
            onRestartServer?()
        }
    }

    @objc private func deleteSpeech() {
        guard UI.confirm("Delete the speech tools?", "They take \(speechSize.stringValue). If you switch Ollo back to this Mac, they're downloaded again.", button: "Delete") else { return }
        Storage.remove(Paths.stt)
        refresh()
    }

    @objc private func importNotes() {
        guard UI.confirm("Import meetings from your notes?",
                         """
                         Ollo reads every meeting note in \(Storage.notes.path) and brings back the meetings it doesn't have: their transcripts, summaries, decisions, action items and your notes. Not their audio, which notes don't hold, so they can't be played or transcribed again; they can be summarized again.

                         It does this by itself for new notes as they arrive. Meetings Ollo already has are left as they are, so this is safe to run again.
                         """,
                         button: "Import", destructive: false) else { return }
        onImportNotes?()
        UI.tell("Importing your notes", "The meetings appear on the timeline over the next minute or two. sync.log (Logs, above) lists each one.")
    }

    @objc private func deleteMeetings() {
        guard UI.confirm("Delete all your meetings?",
                         "Every recording, transcript and summary on this Mac (\(meetingsSize.stringValue)) is deleted. Your notes in \(Storage.notes.path) stay; Import from Notes brings the meetings back from them, without their audio.",
                         button: "Delete All Meetings") else { return }
        Task {
            await stopServer?()
            Storage.remove(Paths.data)
            refresh()
            onRestartServer?()
        }
    }

    @objc private func uninstall() {
        let keep = NSButton(checkboxWithTitle: "Also delete my meetings (\(meetingsSize.stringValue))", target: nil, action: nil)
        guard UI.confirm("Uninstall Ollo?",
                         """
                         Removed: the app, the speech tools (\(speechSize.stringValue)), the logs, and Ollo's settings and shortcuts. If Ollo turned off your server's sync job, it's turned back on.

                         Kept: your notes (\(Storage.notes.path)), your keys in 1Password, and LM Studio or Ollama with their models. Your meetings stay too unless you tick the box, so reinstalling finds them again.
                         """,
                         button: "Uninstall", accessory: keep) else { return }
        Task {
            await stopServer?()
            Storage.uninstall(deletingMeetings: keep.state == .on)
        }
    }

    @objc private func showMeetings() { Storage.reveal(Paths.data) }
    @objc private func showNotes() { Storage.reveal(Storage.notes) }
    @objc private func showLogs() { Storage.reveal(Paths.logs.appendingPathComponent("server.log")) }
    @objc private func openObsidian() { Storage.openNotesInObsidian() }

    @objc private func clearLogs() {
        for name in ["server.log", "server.log.1", "sync.log", "sync.log.1"] {
            let file = Paths.logs.appendingPathComponent(name)
            if name.hasSuffix(".1") { Storage.remove(file) } else { try? FileHandle(forWritingTo: file).truncate(atOffset: 0) }
        }
        refresh()
    }
}
