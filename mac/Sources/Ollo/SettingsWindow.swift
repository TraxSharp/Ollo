import AVFoundation
import AppKit
import ServiceManagement

/// Settings (⌘,), in eight tabs: General (where Ollo runs, opening at login), Recording (the inputs Record uses, with a
/// Test), Calendar (the meeting a recording is of, and reminders to record), AI Models (finding and fixing the AI
/// app that writes summaries), Connections (the context sources: GitHub and context servers), Notes & Sync (the vault, its
/// git repo, syncing), Shortcuts, and Storage (what Ollo keeps on this Mac, deleting it, Uninstall).
@MainActor
final class SettingsWindow: NSObject, NSWindowDelegate {
    enum Tab: Int { case general, recording, calendar, models, connections, notes, shortcuts, storage }

    /// The app applies a change of where Ollo runs, restarts its server (after a model change), or stops it (before
    /// deleting what it uses).
    var onModeChange: ((Mode) -> Void)?
    var onRestartServer: (() -> Void)?
    var stopServer: (() async -> Void)?
    /// AI Models: download the speech tools (asks first, with what comes from where).
    var onDownloadSpeech: (() -> Void)?
    /// Notes & Sync: Sync now, syncing on its own (the page asks the server), and the vault's state from the page.
    var onSyncNow: (() -> Void)?
    var onAutoSync: ((Bool) -> Void)?
    var vault: VaultInfo? {
        get { notes.vault }
        set { notes.vault = newValue }
    }
    /// Whether Ollo's page is shown in its window: Sync Now and syncing on its own go through it.
    var pageShown: Bool {
        get { notes.pageShown }
        set { notes.pageShown = newValue }
    }
    /// How starting Ollo is going, under General's Keys: a spinner while it starts, then how it went.
    func showRun(_ text: String, working: Bool) {
        general.showRun(text, working: working)
    }

    /// The recording inputs changed: the page is told.
    var onRecordingChange: (() -> Void)?
    /// Offers every note in the vault to Ollo again, to bring back the meetings it doesn't have.
    var onImportNotes: (() -> Void)?
    /// Opens a place in the main window (the setup checklist, the word corrections).
    var onOpen: ((PagePlace) -> Void)?
    /// Updates: General's "Check for updates automatically".
    var updater: Updater? {
        get { general.updater }
        set { general.updater = newValue }
    }

    /// Calendar: the reminders to record, started or stopped as its switches change.
    var reminder: RecordReminder? {
        get { calendar.reminder }
        set { calendar.reminder = newValue }
    }

    private var window: NSWindow?
    private var tabs: NSTabViewController?
    private let general = GeneralPane()
    private let recording = RecordingPane()
    private let calendar = CalendarPane()
    private let models = ModelsPane()
    private let connections = ConnectionsPane()
    private let notes = NotesPane()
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
        recording.onChange = { [weak self] in self?.onRecordingChange?() }
        notes.onSyncNow = { [weak self] in self?.onSyncNow?() }
        notes.onAutoSync = { [weak self] in self?.onAutoSync?($0) }
        notes.onImportNotes = { [weak self] in self?.onImportNotes?() }
        models.onApply = { [weak self] in self?.onRestartServer?() }
        models.onDownloadSpeech = { [weak self] in self?.onDownloadSpeech?() }
        connections.onApply = { [weak self] in self?.onRestartServer?() }
        storage.stopServer = { [weak self] in await self?.stopServer?() }
        storage.onRestartServer = { [weak self] in self?.onRestartServer?() }

        let controller = SettingsTabs()
        controller.tabStyle = .toolbar
        controller.onSelect = { [weak self] in self?.fit() }
        for (pane, title, symbol) in [(general as NSViewController, "General", "gearshape"), (recording, "Recording", "mic"),
                                      (calendar, "Calendar", "calendar"), (models, "AI Models", "sparkles"),
                                      (connections, "Connections", "link"),
                                      (notes, "Notes & Sync", "arrow.triangle.2.circlepath"),
                                      (shortcuts, "Shortcuts", "keyboard"), (storage, "Storage", "internaldrive")] {
            let page = ScrollingPage(pane)
            page.onResize = { [weak self, weak page] in
                guard let self, let page, self.tabs?.tabViewItems[self.tabs?.selectedTabViewItemIndex ?? 0].viewController === page else { return }
                self.fit()
            }
            let item = NSTabViewItem(viewController: page)
            item.label = title
            // The window's title is the tab's ("Recording"), not "Untitled".
            pane.title = title
            page.title = title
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
        recording.refresh()
        calendar.refresh()
        models.refresh()
        connections.refresh()
        notes.refresh()
        shortcuts.refresh()
        storage.refresh()
        fit()
    }

    /// Each tab's size, from its page, measured again whenever the page changes (a check that finishes, a provider
    /// chosen, a row shown) and when the tab is chosen: measured only as the window opened, a page that grew after
    /// was cut off at the bottom, which is where AI Models keeps the cloud model. No taller than the screen: a longer
    /// page scrolls.
    private func fit() {
        let maxHeight = SettingsSize.maxHeight(screen: (window?.screen ?? NSScreen.main)?.visibleFrame.height)
        for item in tabs?.tabViewItems ?? [] {
            guard let page = item.viewController as? ScrollingPage else { continue }
            page.pane.view.layoutSubtreeIfNeeded()
            page.preferredContentSize = SettingsSize.content(fitting: page.pane.view.fittingSize, minWidth: UI.width + 48, maxHeight: maxHeight)
        }
        if let page = tabs?.tabViewItems[tabs?.selectedTabViewItemIndex ?? 0].viewController, let w = window,
           w.contentRect(forFrameRect: w.frame).size != page.preferredContentSize {
            // Grown or shrunk from the top edge down, as a settings window does, not from the bottom up.
            let old = w.frame
            let frame = w.frameRect(forContentRect: NSRect(origin: .zero, size: page.preferredContentSize))
            w.setFrame(NSRect(x: old.minX, y: old.maxY - frame.height, width: frame.width, height: frame.height), display: true)
        }
    }
}

/// The Settings window's size for a page: as tall as the page, at most the screen's height less room for the title
/// and toolbar.
enum SettingsSize {
    static let chrome: CGFloat = 120

    static func maxHeight(screen: CGFloat?) -> CGFloat {
        max(360, (screen ?? 900) - chrome)
    }

    static func content(fitting: NSSize, minWidth: CGFloat, maxHeight: CGFloat) -> NSSize {
        NSSize(width: max(fitting.width, minWidth), height: min(ceil(fitting.height), maxHeight))
    }
}

/// Settings' tabs, telling the window when another is chosen, so it takes that page's size as it is now.
@MainActor
private final class SettingsTabs: NSTabViewController {
    var onSelect: (() -> Void)?

    override func tabView(_ tabView: NSTabView, didSelect tabViewItem: NSTabViewItem?) {
        super.tabView(tabView, didSelect: tabViewItem)
        onSelect?()
    }
}

/// A Settings page in a scroll view: it scrolls only when taller than the screen allows, and says when it grows or
/// shrinks.
@MainActor
private final class ScrollingPage: NSViewController {
    let pane: NSViewController
    var onResize: (() -> Void)?
    // Set once in loadView, read only in deinit; nonisolated so a plain deinit can remove it (isolated deinit needs
    // Swift 6.2, newer than CI's macos-15). removeObserver is safe from any thread.
    nonisolated(unsafe) private var observer: NSObjectProtocol?
    private var lastHeight: CGFloat = 0

    init(_ pane: NSViewController) {
        self.pane = pane
        super.init(nibName: nil, bundle: nil)
    }

    @available(*, unavailable)
    required init?(coder: NSCoder) { fatalError("not from a nib") }

    override func loadView() {
        let scroll = NSScrollView()
        scroll.hasVerticalScroller = true
        scroll.autohidesScrollers = true
        scroll.drawsBackground = false
        scroll.borderType = .noBorder
        let clip = TopClipView()
        clip.drawsBackground = false
        scroll.contentView = clip
        addChild(pane)
        let page = pane.view
        page.translatesAutoresizingMaskIntoConstraints = false
        scroll.documentView = page
        NSLayoutConstraint.activate([
            page.topAnchor.constraint(equalTo: clip.topAnchor),
            page.leadingAnchor.constraint(equalTo: clip.leadingAnchor),
            page.trailingAnchor.constraint(equalTo: clip.trailingAnchor),
        ])
        page.postsFrameChangedNotifications = true
        observer = NotificationCenter.default.addObserver(forName: NSView.frameDidChangeNotification, object: page, queue: .main) { [weak self] _ in
            MainActor.assumeIsolated {
                guard let self else { return }
                let height = self.pane.view.frame.height
                guard abs(height - self.lastHeight) >= 1 else { return }
                self.lastHeight = height
                // After this layout pass: resizing the window inside it would lay out again.
                DispatchQueue.main.async { [weak self] in self?.onResize?() }
            }
        }
        view = scroll
    }

    deinit {
        if let observer { NotificationCenter.default.removeObserver(observer) }
    }
}

/// A clip view that keeps a page at its top.
private final class TopClipView: NSClipView {
    override var isFlipped: Bool { true }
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
    var updater: Updater?

    private let modePopup = NSPopUpButton()
    private let modeNote = UI.note("")
    private let port = NSTextField()
    private let login = NSButton(checkboxWithTitle: "Open Ollo when I log in (in the menu bar)", target: nil, action: nil)
    private let autoUpdate = NSButton(checkboxWithTitle: "Check for updates automatically", target: nil, action: nil)
    private let updateNote = UI.note("")
    private let keys = UI.note("")
    private let keyPopup = NSPopUpButton()
    private let keyButtons = UI.row([])
    private let commandBox = UI.stack([], spacing: 6)
    private var commandFields: [KeyName: NSTextField] = [:]
    private var commandResults: [KeyName: NSTextField] = [:]
    private let runSpinner = NSProgressIndicator()
    private let runNote = UI.note("", width: 560)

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
        autoUpdate.target = self
        autoUpdate.action = #selector(toggleAutoUpdate)
        keyPopup.target = self
        keyPopup.action = #selector(keySourceChanged)
        buildCommandBox()
        let portLine = UI.labeled("Port on this Mac", UI.row([port, UI.note("Change only if another app already uses it.", width: 360)]))
        view = UI.page([
            UI.heading("Where Ollo runs"),
            UI.labeled("Ollo runs on", modePopup),
            modeNote,
            portLine,
            UI.separator(),
            UI.heading("Starting up"),
            login,
            autoUpdate,
            updateNote,
            UI.separator(),
            UI.heading("Keys"),
            UI.labeled("Keep them in", keyPopup),
            keys,
            keyButtons,
            commandBox,
            UI.row([runSpinner, runNote]),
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
            ? "Recordings are transcribed on this Mac and summarized by your AI app, on this Mac or your own network. They go nowhere else, apart from your notes if you connect them to a git repo, and a cloud model if you turn one on (Settings → AI Models)."
            : "Ollo shows the meetings on \(Config.serverURL?.host ?? "your server"). Choose “A server…” again to change which one."
        port.stringValue = "\(Config.localPort)"
        port.isEnabled = local
        login.state = SMAppService.mainApp.status == .enabled ? .on : .off
        autoUpdate.isEnabled = updater?.isOn == true
        autoUpdate.state = updater?.checksAutomatically == true ? .on : .off
        updateNote.stringValue = updater?.isOn == true
            ? "About once a day. Ollo asks before installing an update, and Ollo → Check for Updates… looks now."
            : "This copy was built without the key release updates are signed with, so it doesn't update itself."
        showKeys()
    }

    func showRun(_ text: String, working: Bool) {
        _ = view
        runSpinner.style = .spinning
        runSpinner.controlSize = .small
        runSpinner.isDisplayedWhenStopped = false
        working ? runSpinner.startAnimation(nil) : runSpinner.stopAnimation(nil)
        runNote.stringValue = text
    }

    /// The two keys (the user key opens Ollo; the sync key sends recordings and notes) and where they're kept.
    private func showKeys() {
        let mode = Config.mode ?? .local
        let source = Keys.source
        keyPopup.removeAllItems()
        for choice in KeySource.allCases {
            let name = choice.name(for: mode)
            keyPopup.addItem(withTitle: choice == KeySource.standard ? "\(name) (recommended)" : name)
            keyPopup.lastItem?.representedObject = choice.rawValue
        }
        if let item = keyPopup.itemArray.first(where: { ($0.representedObject as? String) == source.rawValue }) { keyPopup.select(item) }
        keyButtons.setViews([], in: .leading)
        commandBox.isHidden = source != .command
        switch source {
        case .nothing where mode == .local:
            keys.stringValue = "Ollo makes two random keys each time it starts and keeps them only in memory: nothing to set up, nothing stored. They only stop other apps and websites from reaching Ollo on this Mac. Open in Browser signs the browser in for you."
        case .nothing:
            keys.stringValue = "Ollo asks for your server's keys each time it opens, and keeps them only until it quits. Nothing is stored on this Mac."
        case .keychain where mode == .local:
            keys.stringValue = "Two random keys, made once and kept in your login Keychain (“Ollo user key” and “Ollo sync key”), so they stay the same between launches. " + KeySource.keychainNote
            keyButtons.setViews([ClosureButton(title: "Make New Keys") { [weak self] in
                Keychain.delete()
                self?.onRestartServer?()
            }], in: .leading)
        case .keychain:
            keys.stringValue = Keychain.has
                ? "Your server's keys are in your login Keychain (“Ollo user key” and “Ollo sync key”). " + KeySource.keychainNote
                : "Ollo asks for your server's keys (its setup printed them) and keeps them in your login Keychain. " + KeySource.keychainNote
            keyButtons.setViews([ClosureButton(title: "Enter the Keys Again…") { [weak self] in
                do { try Keys.ask(save: true); self?.onRestartServer?() } catch {}
                self?.showKeys()
            }], in: .leading)
        case .command:
            keys.stringValue = (mode == .local
                ? "Ollo runs a command for each key when it starts, such as your password manager's, and uses the first line it prints. It never writes keys anywhere: with no commands set yet, it makes new keys and shows them once, to save in your password manager."
                : "Ollo runs a command for each key when it opens, such as your password manager's, and uses the first line it prints. It never writes keys anywhere.")
                + " The sync job runs the sync key's command itself, only when it has something to send. Each command gets a minute, so a password manager can ask to be unlocked."
            for name in [KeyName.user, .sync] {
                commandFields[name]?.stringValue = Config.keyCommand(name) ?? ""
                commandResults[name]?.stringValue = ""
            }
        }
    }

    /// The two command fields, each with a Test that runs it and says only whether it gave a valid key.
    private func buildCommandBox() {
        for name in [KeyName.user, .sync] {
            let field = NSTextField()
            field.placeholderString = KeyCommand.examples(name)[2].command
            field.font = .monospacedSystemFont(ofSize: NSFont.systemFontSize, weight: .regular)
            field.widthAnchor.constraint(equalToConstant: 330).isActive = true
            field.cell?.sendsActionOnEndEditing = true
            field.target = self
            field.action = #selector(commandChanged)
            let result = UI.note("", width: UI.width - 140)
            let test = ClosureButton(title: "Test") { [weak self] in self?.test(name) }
            commandFields[name] = field
            commandResults[name] = result
            commandBox.addArrangedSubview(UI.labeled(name == .user ? "User key command" : "Sync key command", UI.row([field, test])))
            commandBox.addArrangedSubview(UI.labeled("", result))
        }
        let examples = KeyCommand.examples(.user).map { "\($0.manager): \($0.command)" }.joined(separator: "\n")
        commandBox.addArrangedSubview(UI.note("For example, for the user key:\n" + examples))
    }

    @objc private func commandChanged() {
        var changed = false
        for (name, field) in commandFields where field.stringValue.trimmingCharacters(in: .whitespacesAndNewlines) != (Config.keyCommand(name) ?? "") {
            Config.setKeyCommand(name, field.stringValue)
            changed = true
        }
        guard changed else { return }
        Keys.forget()
        onRestartServer?()
    }

    private func test(_ name: KeyName) {
        guard let command = commandFields[name]?.stringValue, !command.trimmingCharacters(in: .whitespaces).isEmpty else {
            commandResults[name]?.stringValue = "Type a command first."
            return
        }
        commandResults[name]?.stringValue = "Running it…"
        Task {
            do {
                _ = try await KeyCommand.run(command)
                commandResults[name]?.stringValue = "OK, a valid key."
            } catch let failure as KeyCommand.Failure {
                commandResults[name]?.stringValue = failure.said.isEmpty ? failure.message : "\(failure.message)\n\(failure.said)"
            } catch {
                commandResults[name]?.stringValue = error.localizedDescription
            }
        }
    }

    @objc private func toggleAutoUpdate() {
        updater?.checksAutomatically = autoUpdate.state == .on
    }

    @objc private func keySourceChanged() {
        guard let raw = keyPopup.selectedItem?.representedObject as? String, let chosen = KeySource(rawValue: raw), chosen != Keys.source else { return }
        Config.keySource = chosen
        Keys.forget()
        showKeys()
        // The server (or the page) starts again with keys from the new place.
        onRestartServer?()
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
    var onApply: (() -> Void)? {
        didSet { cloud.onApply = onApply }
    }
    var onDownloadSpeech: (() -> Void)?
    private let cloud = CloudSection()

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
    private let onDemand = NSButton(checkboxWithTitle: "Load the model only while summarizing", target: nil, action: nil)
    private let onDemandNote = UI.note("", width: UI.width - 140)
    private let apply = NSButton()
    private let spinner = NSProgressIndicator()
    private let speechNote = UI.note("", width: UI.width - 160)
    private let speechButton = NSButton()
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
            UI.note("Ollo transcribes meetings itself. To summarize them and answer questions about them, it uses a free AI app on this Mac, or on a computer of your own network. Ollo refuses any other address, unless you turn on a cloud model below: then that provider's one address too, for meetings outside Keep-local projects."),
            statusBox,
            UI.separator(),
            UI.labeled("AI app", UI.row([appPopup, UI.button("Check Again", self, #selector(check)), spinner])),
            addressRow,
            UI.labeled("Model", modelPopup),
            UI.labeled("", onDemand),
            UI.labeled("", onDemandNote),
            UI.labeled("Search by meaning", embedPopup),
            UI.note("Optional: an embedding model lets search and Ask find meetings by what they mean, not only the words used. LM Studio comes with one (nomic embed text).", width: UI.width - 140),
            advanced,
            UI.row([apply]),
            UI.separator(),
            cloud.view,
            UI.separator(),
            UI.heading("Speech tools"),
            UI.row([speechNote, speechButton]),
        ])
    }

    /// Transcribing on this Mac needs the speech tools: whether they're here, and a way to download them.
    private func showSpeech(local: Bool) {
        let ready = SpeechTools.ready()
        speechButton.title = "Download…"
        speechButton.bezelStyle = .rounded
        speechButton.target = self
        speechButton.action = #selector(downloadSpeech)
        speechButton.isHidden = !local || ready
        speechNote.stringValue = !local ? "Your server transcribes, with its own speech tools."
            : ready ? "Downloaded and checked: Ollo transcribes on this Mac."
            : "Not downloaded yet, so Ollo can't transcribe on this Mac. \(SpeechTools.plan.size(SpeechTools.plan.total)) from GitHub and ffmpeg.martin-riedl.de, each file checked against a pinned hash; Download… shows the list first."
    }

    @objc private func downloadSpeech() { onDownloadSpeech?() }

    func refresh() {
        _ = view
        let local = Config.mode != .remote
        view.subviews.forEach { setEnabled($0, local) }
        showSpeech(local: local)
        cloud.refresh(remote: !local)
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
        onDemand.state = Config.modelOnDemand ? .on : .off
        onDemand.target = self
        onDemand.action = #selector(toggleOnDemand)
        check()
    }

    /// Takes effect at once: the server starts again with it (it decides when to load and unload).
    @objc private func toggleOnDemand() {
        Config.modelOnDemand = onDemand.state == .on
        onApply?()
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
        guard base.isEmpty || PrivateNetwork.allows(url: base) else {
            spinner.stopAnimation(nil)
            found = nil
            return show(icon: "xmark.octagon.fill", tint: .systemRed, title: "That address isn't on your own network", text: PrivateNetwork.refusal(base))
        }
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
        onDemandNote.stringValue = app == .lmStudio
            ? "Frees the model's memory\(model.sizeText.map { " (\($0))" } ?? "") between meetings: Ollo loads it with room for long meetings when a summary is due (that takes a few seconds more), and unloads it after ten quiet minutes. A model you loaded yourself is left alone."
            : app == .ollama ? "Ollama already unloads a model five minutes after it was last used." : ""
        onDemand.isEnabled = app == .lmStudio
        if Config.modelOnDemand, app == .lmStudio, model.loaded == true {
            // Loaded by you (or before the switch): Ollo leaves it alone, so it never frees the memory.
            show(icon: "info.circle", tint: .secondaryLabelColor, title: "Loaded now, outside Ollo's hands",
                 text: "\(model.id) was loaded in LM Studio\(model.context.map { " with room for \(NumberFormatter.localizedString(from: $0 as NSNumber, number: .decimal)) tokens" } ?? ""). Ollo never unloads a model you loaded, so it stays in memory. Unload it once and Ollo loads it itself from then on, with room for long meetings.")
            if AIModels.lms != nil {
                fix("Let Ollo Manage It", primary: true) { [weak self] in
                    self?.runLMS(["unload", model.id], doing: "Unloading \(model.id)…")
                }
            }
            return
        }
        if Config.modelOnDemand, app == .lmStudio {
            show(icon: "checkmark.circle.fill", tint: .systemGreen, title: "Ready: loaded only while summarizing",
                 text: "\(model.id) is \(model.loaded == true ? "loaded now" : "on disk, not using memory now"). Ollo loads it with room for long meetings when a summary is due, and unloads it after ten quiet minutes.")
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
        guard base.isEmpty || PrivateNetwork.allows(url: base) else {
            UI.tell("That address isn't on your own network", PrivateNetwork.refusal(base))
            return
        }
        Config.modelURL = base
        Config.model = modelPopup.selectedItem?.representedObject as? String
        Config.embeddingModel = embedPopup.selectedItem?.representedObject as? String
        Config.decisionModel = decision.stringValue.trimmingCharacters(in: .whitespaces)
        onApply?()
        check()
    }
}

/// Settings → AI Models: the opt-in cloud model. Off by default; turning it on shows what is sent, once, and the day
/// you agree is kept (CloudSettings.consent), so it never asks again. The server starts again with it, or without it.
@MainActor
private final class CloudSection: NSObject {
    var onApply: (() -> Void)?

    private let statusIcon = NSImageView()
    private let status = UI.wrapping("", width: UI.width - 40)
    private let providerPopup = NSPopUpButton()
    private let url = NSTextField()
    private let urlRow = NSStackView()
    private let model = NSTextField()
    private let decisionModel = NSTextField()
    private let embeddingModel = NSTextField()
    private let key = NSSecureTextField()
    private let keyCommand = NSTextField()
    private let keyNote = UI.note("", width: UI.width - 140)
    private let searchNote = UI.note("", width: UI.width - 140)
    private let turnOn = NSButton()
    private let turnOff = NSButton()
    private(set) lazy var view: NSStackView = build()

    private var chosen: CloudProvider? {
        let i = providerPopup.indexOfSelectedItem
        return i >= 1 && i <= CloudProvider.allCases.count ? CloudProvider.allCases[i - 1] : nil
    }

    private func build() -> NSStackView {
        statusIcon.symbolConfiguration = .init(pointSize: 18, weight: .regular)
        providerPopup.addItems(withTitles: ["Off: only the AI app on this Mac"] + CloudProvider.allCases.map(\.name))
        providerPopup.target = self
        providerPopup.action = #selector(providerChanged)
        url.placeholderString = "https://llm.example.com/v1"
        for field in [url, model, decisionModel, embeddingModel, key, keyCommand] {
            field.widthAnchor.constraint(equalToConstant: 300).isActive = true
        }
        key.placeholderString = "API key"
        keyCommand.placeholderString = "op read op://Private/Anthropic/credential"
        turnOn.title = "Turn On…"
        turnOff.title = "Turn Off"
        for (b, action) in [(turnOn, #selector(askToTurnOn)), (turnOff, #selector(turnOffCloud))] {
            b.bezelStyle = .rounded
            b.target = self
            b.action = action
        }
        urlRow.addArrangedSubview(UI.labeled("Address", url))
        let statusRow = NSStackView(views: [statusIcon, status])
        statusRow.orientation = .horizontal
        statusRow.alignment = .top
        return UI.stack([
            UI.heading("Cloud model (optional, off by default)"),
            UI.note("Instead of the AI app on this Mac, a provider's model can write the summaries, check them, answer Ask and run the live agenda, for meetings outside projects you mark “Keep local” (the project's ⋯ menu). Speech recognition always stays on this Mac."),
            statusRow,
            UI.labeled("Provider", providerPopup),
            urlRow,
            UI.labeled("Summaries & Ask", model),
            UI.labeled("Checks & live", decisionModel),
            UI.labeled("Search by meaning", embeddingModel),
            UI.labeled("", searchNote),
            UI.labeled("API key", key),
            UI.labeled("Key command", keyCommand),
            UI.labeled("", keyNote),
            UI.row([turnOn, turnOff]),
        ])
    }

    func refresh(remote: Bool) {
        _ = view
        if remote {
            show("info.circle", .secondaryLabelColor, "Ollo runs on \(Config.serverURL?.host ?? "a server"). Its server deployment doesn't support a cloud model yet (docs/server.md): your meetings stay on your server and its model server.")
            return
        }
        let provider = CloudSettings.provider
        providerPopup.selectItem(at: provider.flatMap { CloudProvider.allCases.firstIndex(of: $0) }.map { $0 + 1 } ?? 0)
        url.stringValue = CloudSettings.url ?? ""
        model.stringValue = CloudSettings.model ?? ""
        decisionModel.stringValue = CloudSettings.decisionModel ?? ""
        embeddingModel.stringValue = CloudSettings.embeddingModel ?? ""
        keyCommand.stringValue = CloudSettings.keyCommand ?? ""
        key.stringValue = ""
        providerChanged()
        if CloudSettings.isOn, let provider, let host = CloudSettings.host(provider, url: CloudSettings.url) {
            show("cloud.fill", .systemOrange, "On: \(provider.short) at \(host) writes the summaries of meetings outside Keep-local projects (agreed on \(CloudSettings.consent ?? "?")). The page's sidebar says so on every view.")
        } else {
            show("lock.fill", .systemGreen, "Off: your meetings stay on this Mac and your AI app.")
        }
    }

    @objc private func providerChanged() {
        let provider = chosen
        urlRow.isHidden = provider != .custom
        model.placeholderString = provider?.model ?? (provider == .custom ? "the model's name, as the API lists it" : "")
        decisionModel.placeholderString = provider?.decisionModel ?? (provider == .custom ? "the same model, or a smaller one" : "")
        embeddingModel.placeholderString = provider?.embeddingModel ?? (provider == .anthropic ? "none: Anthropic has no embedding model" : "")
        embeddingModel.isEnabled = provider != .anthropic && provider != nil
        searchNote.stringValue = provider.map { CloudSettings.searchNote($0, localEmbedding: Config.embeddingModel) } ?? ""
        let source = Keys.source
        key.isHidden = source == .command
        keyCommand.superview?.isHidden = source != .command
        key.superview?.isHidden = source == .command
        keyNote.stringValue = switch source {
        case .keychain: "Kept in this Mac's Keychain, with Ollo's other keys. \(KeySource.keychainNote)"
        case .command: "Ollo runs this command for the key each time it starts, as it does for its other keys (Settings → General)."
        case .nothing: "Kept until Ollo quits, as your keys are set to be (Settings → General): you type it again after each start."
        }
        turnOn.isEnabled = provider != nil
        turnOff.isEnabled = CloudSettings.isOn
    }

    private func show(_ icon: String, _ tint: NSColor, _ text: String) {
        statusIcon.image = NSImage(systemSymbolName: icon, accessibilityDescription: nil)
        statusIcon.contentTintColor = tint
        status.stringValue = text
    }

    private func trimmed(_ field: NSTextField) -> String? {
        let text = field.stringValue.trimmingCharacters(in: .whitespacesAndNewlines)
        return text.isEmpty ? nil : text
    }

    /// The warning, once; then the settings, the key and the day, and the server starts again with the cloud model.
    @objc private func askToTurnOn() {
        guard let provider = chosen else { return }
        let address = provider == .custom ? trimmed(url) : nil
        guard let host = CloudSettings.host(provider, url: address) else {
            return UI.tell("That address can't be used", "A cloud model's address must be https://, with a host name, such as https://llm.example.com/v1.")
        }
        if provider == .custom, trimmed(model) == nil {
            return UI.tell("Which model?", "Type the model's name as the API lists it.")
        }
        let typedKey = trimmed(key)
        let command = trimmed(keyCommand)
        switch Keys.source {
        case .command where command == nil:
            return UI.tell("No key command", "Type the command that prints the API key, such as your password manager's.")
        case .keychain where typedKey == nil && (try? Keychain.readCloud()) == nil, .nothing where typedKey == nil:
            return UI.tell("No API key", "Paste the provider's API key first.")
        default:
            break
        }
        let alert = NSAlert()
        alert.alertStyle = .warning
        alert.messageText = "Send your meetings to \(provider.short)?"
        alert.informativeText = CloudSettings.warning(host: host)
        alert.addButton(withTitle: "I Agree, Turn It On")
        alert.addButton(withTitle: "Cancel")
        guard alert.runModal() == .alertFirstButtonReturn else { return }
        do {
            if let typedKey { try CloudKey.save(typedKey) }
        } catch {
            return UI.tell("The key wasn't kept", error.localizedDescription)
        }
        CloudSettings.keyCommand = command
        CloudSettings.url = address
        CloudSettings.model = trimmed(model)
        CloudSettings.decisionModel = trimmed(decisionModel)
        CloudSettings.embeddingModel = provider == .anthropic ? nil : trimmed(embeddingModel)
        CloudSettings.provider = provider
        CloudSettings.consent = CloudSettings.today()
        refresh(remote: false)
        onApply?()
    }

    @objc private func turnOffCloud() {
        CloudSettings.turnOff()
        CloudKey.forget()
        refresh(remote: false)
        onApply?()
    }
}

// MARK: - Connections

/// The context sources: a live meeting looks up the issues and pull requests named in it, in GitHub and the context
/// servers set here, and shows a card. The GitHub token has its own source (none, the Keychain, or a command, `gh auth token` unless
/// changed); a Test runs the command and says only whether it printed a token. Use These Settings keeps them and
/// starts the server again with them.
@MainActor
private final class ConnectionsPane: NSViewController {
    var onApply: (() -> Void)?

    private let remoteNote = UI.wrapping("", width: UI.width)
    private let sourcePopup = NSPopUpButton()
    private let command = NSTextField()
    private let commandRow = NSStackView()
    private let commandResult = UI.note("", width: UI.width - 140)
    private let token = NSSecureTextField()
    private let tokenRow = NSStackView()
    private let sourceNote = UI.note("", width: UI.width - 140)
    private let owners = NSTextField()
    private let aliases = NSTextView()
    private let aliasesScroll = NSScrollView()
    private let servers = NSTextView()
    private let serversScroll = NSScrollView()
    private let serversResult = UI.note("", width: UI.width - 140)
    private let jiraSite = NSTextField()
    private let jiraEmail = NSTextField()
    private let jiraProjects = NSTextField()
    private let jiraSourcePopup = NSPopUpButton()
    private let jiraCommand = NSTextField()
    private let jiraCommandRow = NSStackView()
    private let jiraToken = NSSecureTextField()
    private let jiraTokenRow = NSStackView()
    private let apply = NSButton()

    private var chosenJiraSource: KeySource {
        (jiraSourcePopup.selectedItem?.representedObject as? String).flatMap(KeySource.init(rawValue:)) ?? .nothing
    }

    private var chosenSource: KeySource {
        (sourcePopup.selectedItem?.representedObject as? String).flatMap(KeySource.init(rawValue:)) ?? .command
    }

    override func loadView() {
        for source in KeySource.allCases {
            sourcePopup.addItem(withTitle: ContextSettings.name(source))
            sourcePopup.lastItem?.representedObject = source.rawValue
        }
        sourcePopup.target = self
        sourcePopup.action = #selector(sourceChanged)
        command.placeholderString = ContextSettings.defaultKeyCommand
        command.font = .monospacedSystemFont(ofSize: NSFont.systemFontSize, weight: .regular)
        token.placeholderString = "A token that can read your repositories"
        owners.placeholderString = "acme; me"
        for field in [command, token, owners] { field.widthAnchor.constraint(equalToConstant: 330).isActive = true }
        for source in KeySource.allCases {
            jiraSourcePopup.addItem(withTitle: JiraSettings.name(source))
            jiraSourcePopup.lastItem?.representedObject = source.rawValue
        }
        jiraSourcePopup.target = self
        jiraSourcePopup.action = #selector(jiraSourceChanged)
        jiraSite.placeholderString = "https://acme.atlassian.net"
        jiraEmail.placeholderString = "you@example.org"
        jiraProjects.placeholderString = "WID; SHOP"
        jiraCommand.placeholderString = "The command that prints the API token"
        jiraCommand.font = .monospacedSystemFont(ofSize: NSFont.systemFontSize, weight: .regular)
        jiraToken.placeholderString = "An Atlassian API token"
        for field in [jiraSite, jiraEmail, jiraProjects, jiraCommand, jiraToken] { field.widthAnchor.constraint(equalToConstant: 330).isActive = true }
        jiraCommandRow.addArrangedSubview(UI.labeled("Token command", jiraCommand))
        jiraTokenRow.addArrangedSubview(UI.labeled("API token", jiraToken))

        aliases.isRichText = false
        aliases.font = .monospacedSystemFont(ofSize: NSFont.systemFontSize, weight: .regular)
        aliases.isAutomaticQuoteSubstitutionEnabled = false
        aliases.isAutomaticDashSubstitutionEnabled = false
        aliases.isAutomaticTextReplacementEnabled = false
        aliases.isAutomaticSpellingCorrectionEnabled = false
        aliases.isVerticallyResizable = true
        aliases.autoresizingMask = [.width]
        aliases.textContainer?.widthTracksTextView = true
        aliasesScroll.documentView = aliases
        aliasesScroll.hasVerticalScroller = true
        aliasesScroll.borderType = .bezelBorder
        aliasesScroll.widthAnchor.constraint(equalToConstant: 330).isActive = true
        aliasesScroll.heightAnchor.constraint(equalToConstant: 72).isActive = true

        servers.isRichText = false
        servers.font = .monospacedSystemFont(ofSize: NSFont.systemFontSize, weight: .regular)
        servers.isAutomaticQuoteSubstitutionEnabled = false
        servers.isAutomaticDashSubstitutionEnabled = false
        servers.isAutomaticTextReplacementEnabled = false
        servers.isAutomaticSpellingCorrectionEnabled = false
        servers.isAutomaticLinkDetectionEnabled = false
        servers.isVerticallyResizable = true
        servers.autoresizingMask = [.width]
        servers.textContainer?.widthTracksTextView = true
        serversScroll.documentView = servers
        serversScroll.hasVerticalScroller = true
        serversScroll.borderType = .bezelBorder
        serversScroll.widthAnchor.constraint(equalToConstant: 330).isActive = true
        serversScroll.heightAnchor.constraint(equalToConstant: 56).isActive = true

        apply.title = "Use These Settings"
        apply.bezelStyle = .rounded
        apply.target = self
        apply.action = #selector(applyChanges)

        commandRow.addArrangedSubview(UI.labeled("Token command", UI.row([command, ClosureButton(title: "Test") { [weak self] in self?.test() }])))
        tokenRow.addArrangedSubview(UI.labeled("Token", token))
        let aliasesLabel = NSTextField(labelWithString: "Spoken names")
        aliasesLabel.alignment = .right
        aliasesLabel.widthAnchor.constraint(equalToConstant: 130).isActive = true
        let aliasesLine = NSStackView(views: [aliasesLabel, aliasesScroll])
        aliasesLine.orientation = .horizontal
        aliasesLine.alignment = .top
        aliasesLine.spacing = 8
        let serversLabel = NSTextField(labelWithString: "Addresses")
        serversLabel.alignment = .right
        serversLabel.widthAnchor.constraint(equalToConstant: 130).isActive = true
        let serversLine = NSStackView(views: [serversLabel, serversScroll])
        serversLine.orientation = .horizontal
        serversLine.alignment = .top
        serversLine.spacing = 8

        view = UI.page([
            UI.note("When someone in a live meeting names an issue or a pull request (“PR 238 in WidgetShop”), Ollo looks it up here and shows a card. Only the reference goes out, never the transcript."),
            remoteNote,
            UI.heading("GitHub"),
            UI.labeled("Token from", sourcePopup),
            commandRow,
            UI.labeled("", commandResult),
            tokenRow,
            UI.labeled("", sourceNote),
            UI.labeled("Owners", owners),
            UI.labeled("", UI.note("Accounts and organizations whose repositories may be named, separated by ; (empty: every repository the token can read).", width: UI.width - 140)),
            aliasesLine,
            UI.labeled("", UI.note("One per line, for names speech recognition gets wrong or people shorten: shopfront=acme/WidgetShop", width: UI.width - 140)),
            UI.separator(),
            UI.heading("Jira"),
            UI.labeled("Site", jiraSite),
            UI.labeled("Email", jiraEmail),
            UI.labeled("Token from", jiraSourcePopup),
            jiraCommandRow,
            jiraTokenRow,
            UI.labeled("Projects", jiraProjects),
            UI.labeled("", UI.note("Jira Cloud, with an API token from id.atlassian.com (Security → API tokens). Issues are named by key: “WID-238”. Projects separated by ; (empty: every project the account sees).", width: UI.width - 140)),
            UI.separator(),
            UI.heading("Context servers"),
            serversLine,
            UI.labeled("", serversResult),
            UI.labeled("", UI.note("One address per line, for trackers that speak Ollo's context server protocol, such as https://tracker.example.org. Sign in to each in the Ollo window's Settings. Empty: none.", width: UI.width - 140)),
            UI.separator(),
            UI.row([apply]),
            UI.note("Ollo's server starts again with these settings, which takes a few seconds."),
        ])
    }

    func refresh() {
        _ = view
        let remote = Config.mode == .remote
        remoteNote.isHidden = !remote
        apply.isEnabled = !remote
        remoteNote.stringValue = "Ollo runs on \(Config.serverURL?.host ?? "a server"), which has its own context sources: set them there (docs/server.md). These are for Ollo on this Mac."
        let source = ContextSettings.githubKeySource
        if let item = sourcePopup.itemArray.first(where: { ($0.representedObject as? String) == source.rawValue }) { sourcePopup.select(item) }
        command.stringValue = ContextSettings.githubKeyCommand ?? ""
        commandResult.stringValue = ""
        token.stringValue = ""
        owners.stringValue = (ContextSettings.githubOwners ?? "").replacingOccurrences(of: ";", with: "; ")
        aliases.string = ContextSettings.aliasLines(ContextSettings.aliases)
        servers.string = ContextSettings.servers.joined(separator: "\n")
        serversResult.stringValue = ""
        jiraSite.stringValue = JiraSettings.url ?? ""
        jiraEmail.stringValue = JiraSettings.email ?? ""
        jiraProjects.stringValue = (JiraSettings.projects ?? "").replacingOccurrences(of: ";", with: "; ")
        jiraCommand.stringValue = JiraSettings.keyCommand ?? ""
        jiraToken.stringValue = ""
        let jiraSource = JiraSettings.keySource
        if let item = jiraSourcePopup.itemArray.first(where: { ($0.representedObject as? String) == jiraSource.rawValue }) { jiraSourcePopup.select(item) }
        sourceChanged()
        jiraSourceChanged()
    }

    @objc private func jiraSourceChanged() {
        jiraCommandRow.isHidden = chosenJiraSource != .command
        jiraTokenRow.isHidden = chosenJiraSource != .keychain
    }

    /// Checks and keeps the Jira settings; a message when they can't be used, nil when kept.
    private func keepJira() -> (title: String, text: String)? {
        let site = trimmed(jiraSite.stringValue)
        let source = chosenJiraSource
        if source != .nothing {
            guard let site, JiraSettings.siteRefusal(site) == nil else {
                return ("That Jira site can't be used", JiraSettings.siteRefusal(site ?? "") ?? "Type the site as https://acme.atlassian.net.")
            }
            guard trimmed(jiraEmail.stringValue) != nil else { return ("No Jira email", "Type the email of the Atlassian account the API token belongs to.") }
        }
        if source == .command, trimmed(jiraCommand.stringValue) == nil {
            return ("No Jira token command", "Type the command that prints the API token, such as your password manager's.")
        }
        if source == .keychain, let typed = trimmed(jiraToken.stringValue) {
            guard JiraSettings.looksLikeToken(typed) else { return ("That isn't an Atlassian API token", "A token is 20 or more letters, digits, _, - and =.") }
            do { try Keychain.saveJira(typed) } catch { return ("The Jira token wasn't kept", error.localizedDescription) }
        }
        if source != .keychain { Keychain.deleteJira() } // a token kept for Jira and no longer used doesn't stay
        JiraSettings.url = site
        JiraSettings.email = trimmed(jiraEmail.stringValue)
        JiraSettings.projects = jiraProjects.stringValue
        if source == .command { JiraSettings.keyCommand = trimmed(jiraCommand.stringValue) }
        JiraSettings.keySource = source
        return nil
    }

    @objc private func sourceChanged() {
        let source = chosenSource
        commandRow.isHidden = source != .command
        commandResult.superview?.isHidden = source != .command
        tokenRow.isHidden = source != .keychain
        sourceNote.stringValue = switch source {
        case .command: "Ollo runs this command for the token each time it starts and uses the first line it prints. With the GitHub CLI signed in, gh auth token is all it takes."
        case .keychain: "Paste a token to keep it in this Mac's Keychain (“Ollo GitHub token”); leave it empty to keep the one there. \(KeySource.keychainNote)"
        case .nothing: "No token: meetings show no GitHub cards."
        }
    }

    private func trimmed(_ text: String) -> String? {
        let t = text.trimmingCharacters(in: .whitespacesAndNewlines)
        return t.isEmpty ? nil : t
    }

    /// Runs the command and says only whether it printed something that looks like a token: never the token.
    private func test() {
        guard let text = trimmed(command.stringValue) else {
            commandResult.stringValue = "Type a command first."
            return
        }
        commandResult.stringValue = "Running it…"
        Task {
            do {
                _ = try await GitHubToken.run(text)
                commandResult.stringValue = "OK, it printed a GitHub token."
            } catch let failure as KeyCommand.Failure {
                commandResult.stringValue = failure.said.isEmpty ? failure.message : "\(failure.message)\n\(failure.said)"
            } catch {
                commandResult.stringValue = error.localizedDescription
            }
            view.needsLayout = true
        }
    }

    /// The addresses as typed, and why the first that can't be used can't (nil when all can).
    private func checkServers() -> (addresses: [String], refusal: String?) {
        let addresses = ContextSettings.servers(lines: servers.string)
        let refusal = addresses.lazy.compactMap(ContextSettings.serverRefusal).first
        serversResult.stringValue = refusal ?? ""
        return (addresses, refusal)
    }

    @objc private func applyChanges() {
        let (addresses, refusal) = checkServers()
        if let refusal {
            return UI.tell("That context server's address can't be used", refusal)
        }
        let aliasText = ContextSettings.aliases(lines: aliases.string)
        let bad = ContextSettings.badAliases(aliasText)
        guard bad.isEmpty else {
            return UI.tell("Some spoken names can't be used", "Each line is spoken words, =, then owner/repository, such as shopfront=acme/WidgetShop. Not: \(bad.joined(separator: ", ")).")
        }
        let source = chosenSource
        let commandText = trimmed(command.stringValue)
        if source == .command, commandText == nil {
            return UI.tell("No token command", "Type the command that prints the token, such as gh auth token.")
        }
        if source == .keychain, let typed = trimmed(token.stringValue) {
            guard ContextSettings.looksLikeToken(typed) else {
                return UI.tell("That isn't a GitHub token", "A token is 20 or more letters, digits and underscores, such as one that starts with ghp_ or github_pat_.")
            }
            do { try Keychain.saveGitHub(typed) } catch { return UI.tell("The token wasn't kept", error.localizedDescription) }
        }
        if let problem = keepJira() { return UI.tell(problem.title, problem.text) }
        if source == .command { ContextSettings.githubKeyCommand = commandText }
        ContextSettings.githubKeySource = source
        ContextSettings.githubOwners = owners.stringValue
        ContextSettings.aliases = aliasText
        ContextSettings.servers = addresses
        refresh()
        onApply?()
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

// MARK: - Recording

/// What Record records: your microphone, and where the other people on a call come from (everything this Mac plays,
/// BlackHole, or nobody), with a Test that shows both levels. Record in the window then just starts; its ▾ is for a
/// one-off exception. The page gets these choices by the inputs' names (MainWindow.recordingChoice).
@MainActor
private final class RecordingPane: NSViewController {
    var onChange: (() -> Void)?

    private let micPopup = NSPopUpButton()
    private let callPopup = NSPopUpButton()
    private let callNote = UI.note("")
    private let callFixes = UI.row([])
    private let micNote = UI.note("")
    private let micFixes = UI.row([])
    private let testButton = NSButton(title: "Test", target: nil, action: nil)
    private let youLevel = RecordingPane.indicator()
    private let callLevel = RecordingPane.indicator()
    private let testNote = UI.note("")
    private let you = LevelMeter()
    private let call = LevelMeter()
    private var timer: Timer?
    private var loudestCall: Float = 0

    private static func indicator() -> NSLevelIndicator {
        let l = NSLevelIndicator()
        l.levelIndicatorStyle = .continuousCapacity
        l.minValue = 0
        l.maxValue = 1
        l.warningValue = 0.85
        l.criticalValue = 0.95
        l.widthAnchor.constraint(equalToConstant: 260).isActive = true
        return l
    }

    override func loadView() {
        for p in [micPopup, callPopup] {
            p.target = self
            p.action = #selector(changed)
            p.widthAnchor.constraint(greaterThanOrEqualToConstant: 320).isActive = true
        }
        testButton.target = self
        testButton.action = #selector(toggleTest)
        testButton.bezelStyle = .rounded
        view = UI.page([
            UI.note("Record uses these every time, so it starts right away. Its ▾ in the Ollo window picks something else for one meeting."),
            UI.heading("You"),
            UI.labeled("Microphone", micPopup),
            micNote,
            micFixes,
            UI.separator(),
            UI.heading("The other people on a call"),
            UI.labeled("Hear them from", callPopup),
            callNote,
            callFixes,
            UI.separator(),
            UI.heading("Test"),
            UI.row([testButton, UI.note("Talk, and play something (a video, the call): both meters should move. Nothing is recorded.", width: 420)]),
            UI.labeled("You", youLevel, labelWidth: 50),
            UI.labeled("Call", callLevel, labelWidth: 50),
            testNote,
        ])
    }

    override func viewWillDisappear() {
        super.viewWillDisappear()
        stopTest()
    }

    func refresh() {
        _ = view
        let inputs = AudioDevices.inputs()
        micPopup.removeAllItems()
        let fallback = AudioDevices.defaultInput.map { "This Mac's default (\($0.name))" } ?? "This Mac's default input"
        add(micPopup, fallback, "")
        for i in inputs where !i.isBlackHole { add(micPopup, i.name, i.name) }
        select(micPopup, Config.recordMic ?? "")

        callPopup.removeAllItems()
        if SystemAudio.available { add(callPopup, "Everything this Mac plays (no extra software)", "system") }
        add(callPopup, "Nobody else: just the microphone", "none")
        for i in inputs.sorted(by: { $0.isBlackHole && !$1.isBlackHole }) { add(callPopup, i.isBlackHole ? "\(i.name) (BlackHole)" : i.name, i.name) }
        select(callPopup, Config.recordCall ?? (SystemAudio.available ? "system" : AudioDevices.blackHole?.name ?? "none"))
        explain()
    }

    private func add(_ popup: NSPopUpButton, _ title: String, _ value: String) {
        popup.addItem(withTitle: title)
        popup.lastItem?.representedObject = value
    }

    private func select(_ popup: NSPopUpButton, _ value: String) {
        if let item = popup.itemArray.first(where: { ($0.representedObject as? String) == value }) { popup.select(item) }
    }

    private var micChoice: String { micPopup.selectedItem?.representedObject as? String ?? "" }
    private var callChoice: String { callPopup.selectedItem?.representedObject as? String ?? "none" }

    @objc private func changed() {
        Config.recordMic = micChoice
        Config.recordCall = callChoice
        explain()
        if timer != nil { startTest() }
        onChange?()
    }

    /// What the chosen inputs need, in words, with the buttons for it.
    private func explain() {
        callFixes.setViews([], in: .leading)
        switch callChoice {
        case "system":
            callNote.stringValue = "Whatever this Mac plays goes on the call side: Zoom, Teams, Meet in a browser tab, a video. Ollo's own sound is left out, and you hear everything as usual. macOS asks once to allow “System Audio Recording Only”. Wear headphones, so the others don't reach your microphone too."
            callFixes.setViews([ClosureButton(title: "Allow…") { SystemAudio.askPermission() },
                                ClosureButton(title: "Open System Settings") { Self.openPrivacy("Privacy_ScreenCapture") }], in: .leading)
        case "none":
            callNote.stringValue = "Fine for a meeting in a room, where your microphone hears everyone. On a call with headphones on, the others aren't recorded."
        default:
            let blackHole = AudioDevices.inputs().first { $0.name == callChoice }?.isBlackHole == true
            callNote.stringValue = blackHole
                ? "BlackHole hears what your call app sends it. In Audio MIDI Setup, make a Multi-Output Device with your headphones and BlackHole 2ch, and set your call app's speaker to it."
                : "This input goes on the call side. Usually that's BlackHole, where a call app's sound arrives; another microphone records the room."
            if blackHole { callFixes.setViews([ClosureButton(title: "Open Audio MIDI Setup") { Self.openAudioMidi() }], in: .leading) }
        }
        if AudioDevices.blackHole == nil, callChoice != "system" {
            callFixes.addView(ClosureButton(title: "Get BlackHole") { NSWorkspace.shared.open(URL(string: "https://existential.audio/blackhole/")!) }, in: .leading)
        }
        micFixes.setViews([], in: .leading)
        switch AVCaptureDevice.authorizationStatus(for: .audio) {
        case .denied, .restricted:
            micNote.stringValue = "Ollo isn't allowed to use the microphone. Turn it on in System Settings → Privacy & Security → Microphone."
            micFixes.setViews([ClosureButton(title: "Open System Settings") { Self.openPrivacy("Privacy_Microphone") }], in: .leading)
        case .notDetermined:
            micNote.stringValue = "macOS asks once to let Ollo use the microphone: Test asks now."
        default:
            micNote.stringValue = ""
        }
    }

    @objc private func toggleTest() {
        timer == nil ? startTest() : stopTest()
    }

    private func startTest() {
        stopTest()
        // @Sendable: AVFoundation answers on its own queue; a main-actor closure would crash when it's called.
        AVCaptureDevice.requestAccess(for: .audio) { @Sendable allowed in
            Task { @MainActor in
                guard allowed else { return self.explain() }
                self.runTest()
            }
        }
    }

    private func runTest() {
        var problems: [String] = []
        let inputs = AudioDevices.inputs()
        let mic = micChoice.isEmpty ? AudioDevices.defaultInput : inputs.first { $0.name == micChoice }
        if let mic { do { try you.start(input: mic.id) } catch { problems.append("The microphone didn't start: \(error.localizedDescription)") } }
        switch callChoice {
        case "none": break
        case "system": do { try call.startSystem() } catch { problems.append(error.localizedDescription) }
        default:
            if let input = inputs.first(where: { $0.name == callChoice }) {
                do { try call.start(input: input.id) } catch { problems.append("\(input.name) didn't start: \(error.localizedDescription)") }
            } else {
                problems.append("\(callChoice) isn't connected.")
            }
        }
        loudestCall = 0
        testNote.stringValue = problems.joined(separator: " ")
        testButton.title = "Stop Test"
        let started = Date()
        timer = Timer.scheduledTimer(withTimeInterval: 0.1, repeats: true) { [weak self] _ in
            MainActor.assumeIsolated {
                guard let self else { return }
                self.youLevel.doubleValue = Double(self.you.level)
                self.callLevel.doubleValue = Double(self.call.level)
                self.loudestCall = max(self.loudestCall, self.call.level)
                if problems.isEmpty, Date().timeIntervalSince(started) > 6, self.loudestCall < 0.05, self.callChoice != "none" {
                    self.testNote.stringValue = self.callChoice == "system"
                        ? "The call side is silent. Play something; if it stays silent, macOS hasn't allowed Ollo to record this Mac's sound yet (Allow…, or Open System Settings, above)."
                        : "The call side is silent. Play something in your call app; if it stays silent, its sound isn't reaching \(self.callChoice)."
                }
            }
        }
    }

    private func stopTest() {
        timer?.invalidate()
        timer = nil
        you.stop()
        call.stop()
        youLevel.doubleValue = 0
        callLevel.doubleValue = 0
        testButton.title = "Test"
    }

    private static func openPrivacy(_ anchor: String) {
        NSWorkspace.shared.open(URL(string: "x-apple.systempreferences:com.apple.preference.security?\(anchor)")!)
    }

    private static func openAudioMidi() {
        if let url = NSWorkspace.shared.urlForApplication(withBundleIdentifier: "com.apple.audio.AudioMIDISetup") {
            NSWorkspace.shared.openApplication(at: url, configuration: .init())
        }
    }
}

// MARK: - Notes & Sync

/// What the page tells the app about the vault's sync (its state on the server, and whether it syncs on its own).
struct VaultInfo: Equatable {
    var state: String
    var autoSync: Bool
    var syncedAt: Date?
}

/// The notes folder (an Obsidian vault), the git repo it syncs with (connected here, not in a terminal), syncing
/// on its own, and bringing meetings back from the notes. The sidebar's sync button keeps the live status and Sync now.
@MainActor
private final class NotesPane: NSViewController {
    var onSyncNow: (() -> Void)?
    var onAutoSync: ((Bool) -> Void)?
    var onImportNotes: (() -> Void)?
    var vault: VaultInfo? { didSet { if isViewLoaded { showSync() } } }
    var pageShown = false { didSet { if isViewLoaded, pageShown != oldValue { showSync() } } }

    private lazy var syncNow = ClosureButton(title: "Sync Now") { [weak self] in self?.onSyncNow?() }
    private let folderNote = UI.note("")
    private let repoNote = UI.wrapping("")
    private let repoButtons = UI.row([])
    private let repoResult = UI.note("")
    private let auto = NSButton(checkboxWithTitle: "Sync on its own, once your notes have been quiet for 5 minutes", target: nil, action: nil)
    private let syncNote = UI.note("")
    private var working = false

    override func loadView() {
        auto.target = self
        auto.action = #selector(toggleAuto)
        view = UI.page([
            UI.heading("Your notes"),
            folderNote,
            UI.row([ClosureButton(title: "Show in Finder") { Storage.reveal(Storage.notes) },
                    ClosureButton(title: "Open in Obsidian") { Storage.openNotesInObsidian() }]),
            UI.separator(),
            UI.heading("Git repo"),
            repoNote,
            repoButtons,
            repoResult,
            UI.separator(),
            UI.heading("Syncing"),
            auto,
            syncNote,
            syncNow,
            UI.separator(),
            UI.heading("Meetings from your notes"),
            UI.note("A note for a meeting Ollo doesn't have (recorded by another copy of Ollo, or before a reinstall) brings the meeting back by itself, without its audio. Import offers every note again."),
            ClosureButton(title: "Import from Notes…") { [weak self] in self?.importNotes() },
        ])
    }

    func refresh() {
        _ = view
        folderNote.stringValue = "\(Storage.notes.path): one note per meeting, with its summary, decisions, action items and transcript. Open it in Obsidian as a vault. Ollo never deletes it."
        showSync()
        Task { await showRepo() }
    }

    private func showRepo() async {
        let remote = await VaultGit.notes.remote()
        if let remote {
            repoNote.stringValue = "Syncs with \(VaultGit.display(remote))"
                + (VaultGit.isHTTPS(remote) ? ", over https with an access token kept in this Mac's Keychain for this repo only" : ", with your SSH key")
                + ". Every sync commits your notes, brings in what others pushed, and pushes."
            repoButtons.setViews([ClosureButton(title: "Check") { [weak self] in self?.run("Checking…") { await VaultGit.notes.check() } },
                                    ClosureButton(title: "Change…") { [weak self] in self?.askForRepo(current: remote) },
                                    ClosureButton(title: "Disconnect") { [weak self] in self?.disconnect() }], in: .leading)
        } else {
            repoNote.stringValue = "Not connected: your notes stay on this Mac. Connect a private git repo (GitHub, Gitea…) to keep them backed up and on your other Macs."
            repoButtons.setViews([ClosureButton(title: "Connect a Repo…") { [weak self] in self?.askForRepo(current: nil) }], in: .leading)
        }
    }

    private func showSync() {
        syncNow.isEnabled = pageShown
        guard pageShown else {
            auto.isEnabled = false
            syncNote.stringValue = "Ollo isn't open yet (it is starting, or couldn't start): syncing can be changed once its window shows your meetings."
            return
        }
        guard let vault else {
            auto.isEnabled = false
            syncNote.stringValue = "Open the Ollo window to see how syncing is going."
            return
        }
        let ready = vault.state != "NotSetUp" && vault.state != "Unknown"
        auto.isEnabled = ready
        auto.state = vault.autoSync ? .on : .off
        if !ready {
            syncNote.stringValue = vault.state == "NotSetUp" ? "Connect a repo above first." : "Waiting for the sync job to report (every 30 seconds)."
        } else if let at = vault.syncedAt {
            syncNote.stringValue = "Last synced \(RelativeDateTimeFormatter().localizedString(for: at, relativeTo: Date()))."
        } else {
            syncNote.stringValue = "Not synced yet."
        }
    }

    @objc private func toggleAuto() {
        onAutoSync?(auto.state == .on)
    }

    private func askForRepo(current: String?) {
        let field = NSTextField(string: current ?? "")
        field.placeholderString = "https://git.example.com/you/notes.git, or github.com/you/notes"
        let user = NSTextField()
        user.placeholderString = "User name (for an https address)"
        let token = NSSecureTextField()
        token.placeholderString = "Access token (for an https address)"
        for f in [field, user, token] { f.widthAnchor.constraint(equalToConstant: 360).isActive = true }
        let create = ClosureButton(title: "Make a Private Repo on GitHub") {
            NSWorkspace.shared.open(URL(string: "https://github.com/new?name=notes&visibility=private")!)
        }
        let box = UI.stack([field, user, token, create], spacing: 8)
        box.frame = NSRect(x: 0, y: 0, width: 360, height: 120)
        let alert = NSAlert()
        alert.messageText = current == nil ? "Connect your notes to a git repo" : "Sync with another repo"
        alert.informativeText = VaultGit.connectText
        alert.accessoryView = box
        alert.addButton(withTitle: "Connect")
        alert.addButton(withTitle: "Cancel")
        alert.window.initialFirstResponder = field
        guard alert.runModal() == .alertFirstButtonReturn else { return }
        guard let address = VaultGit.address(field.stringValue) else {
            UI.tell("That isn't a repo's address", "Paste the address the server shows for cloning: https://…, ssh://… or user@host:….")
            return
        }
        let name = user.stringValue.trimmingCharacters(in: .whitespacesAndNewlines)
        let secret = token.stringValue.trimmingCharacters(in: .whitespacesAndNewlines)
        if VaultGit.isHTTPS(address), name.isEmpty || secret.isEmpty {
            UI.tell("An https repo needs a user name and an access token",
                    "Make a token on the server (in Gitea: Settings → Applications → Generate New Token, with Read and Write for repositories), and paste it with your user name.")
            return
        }
        run("Connecting to \(address)…") {
            VaultGit.isHTTPS(address) ? await VaultGit.notes.connect(address, user: name, token: secret) : await VaultGit.notes.connect(address)
        }
    }

    private func disconnect() {
        guard UI.confirm("Stop syncing with the repo?", "Your notes stay in \(Storage.notes.path) and in the repo; Ollo stops pushing and pulling, and removes the repo's access token from the Keychain if Ollo saved one there.", button: "Disconnect") else { return }
        run("Disconnecting…") { await VaultGit.notes.disconnect() }
    }

    /// Runs a git step, then says how it went in plain words.
    private func run(_ doing: String, _ step: @escaping () async -> VaultGit.Result) {
        guard !working else { return }
        working = true
        repoResult.stringValue = doing
        Task {
            let result = await step()
            working = false
            repoResult.stringValue = result.ok ? "Done: the repo answered." : VaultGit.explain(result.output)
            await showRepo()
            if result.ok { onSyncNow?() }
        }
    }

    private func importNotes() {
        guard UI.confirm("Import meetings from your notes?",
                         """
                         Ollo reads every meeting note in \(Storage.notes.path) and brings back the meetings it doesn't have: their transcripts, summaries, decisions, action items and your notes. Not their audio, which notes don't hold, so they can't be played or transcribed again; they can be summarized again.

                         Meetings Ollo already has are left as they are, so this is safe to run again.
                         """,
                         button: "Import", destructive: false) else { return }
        onImportNotes?()
        UI.tell("Importing your notes", "The meetings appear on the timeline over the next minute or two.")
    }
}

// MARK: - Calendar

/// The calendars on this Mac, off until turned on here: which meeting a recording is of (its title, its people for
/// Name speakers), which calendars count, and a reminder to record a minute before a meeting with other people.
@MainActor
private final class CalendarPane: NSViewController {
    var reminder: RecordReminder?
    private let cal = MeetingCalendar.shared
    private let useBox = NSButton(checkboxWithTitle: "Use the calendars on this Mac", target: nil, action: nil)
    private let remindBox = NSButton(checkboxWithTitle: "Remind me to record, a minute before a meeting with other people", target: nil, action: nil)
    private let accessNote = UI.note("")
    private let accessFixes = UI.row([])
    private let list = UI.stack([], spacing: 6)
    private let scroll = NSScrollView()

    override func loadView() {
        useBox.target = self
        useBox.action = #selector(toggleUse)
        remindBox.target = self
        remindBox.action = #selector(toggleRemind)
        let clip = FlippedView()
        clip.translatesAutoresizingMaskIntoConstraints = false
        list.translatesAutoresizingMaskIntoConstraints = false
        clip.addSubview(list)
        NSLayoutConstraint.activate([
            list.topAnchor.constraint(equalTo: clip.topAnchor, constant: 6),
            list.leadingAnchor.constraint(equalTo: clip.leadingAnchor, constant: 8),
            list.bottomAnchor.constraint(equalTo: clip.bottomAnchor, constant: -6),
            clip.widthAnchor.constraint(equalToConstant: UI.width - 4),
        ])
        scroll.documentView = clip
        scroll.hasVerticalScroller = true
        scroll.borderType = .bezelBorder
        scroll.drawsBackground = false
        scroll.widthAnchor.constraint(equalToConstant: UI.width).isActive = true
        scroll.heightAnchor.constraint(equalToConstant: 150).isActive = true
        view = UI.page([
            UI.note("When you record, Ollo looks for the meeting happening now in your calendars: its title fills in the meeting's, its project is suggested from earlier meetings of the same series, and its people are offered in Name speakers. Ollo reads the calendars only on this Mac, and sends them nowhere."),
            useBox,
            accessNote,
            accessFixes,
            UI.separator(),
            UI.heading("Calendars that count"),
            scroll,
            UI.separator(),
            remindBox,
            UI.note("The reminder has a Record button: it brings Ollo up and starts recording, as the Record shortcut does. Ollo never starts recording on its own."),
        ])
    }

    func refresh() {
        _ = view
        useBox.state = cal.on ? .on : .off
        remindBox.state = cal.remind ? .on : .off
        remindBox.isEnabled = cal.on && cal.hasEventAccess
        accessFixes.setViews([], in: .leading)
        switch cal.eventAccess {
        case .fullAccess:
            accessNote.stringValue = cal.on ? "" : "Turned off: Ollo doesn't read your calendars."
        case .notDetermined:
            accessNote.stringValue = "macOS asks once to let Ollo read your calendars, when you turn this on."
        default:
            accessNote.stringValue = "Ollo isn't allowed to read your calendars. Allow it in System Settings → Privacy & Security → Calendars (with Full Access)."
            accessFixes.setViews([ClosureButton(title: "Open System Settings") {
                NSWorkspace.shared.open(URL(string: "x-apple.systempreferences:com.apple.preference.security?Privacy_Calendars")!)
            }], in: .leading)
        }
        let off = cal.off
        let calendars = cal.on ? cal.calendars() : []
        list.setViews(calendars.map { c in
            let box = ClosureCheckbox(title: c.account.isEmpty ? c.title : "\(c.title) (\(c.account))") { [weak self] on in
                guard let self else { return }
                var now = self.cal.off
                if on { now.remove(c.id) } else { now.insert(c.id) }
                self.cal.off = now
            }
            box.state = off.contains(c.id) ? .off : .on
            return box
        }, in: .top)
        if calendars.isEmpty {
            list.setViews([UI.note(cal.on && cal.hasEventAccess ? "No calendars on this Mac. Add an account in System Settings → Internet Accounts." : "Turn the calendars on to choose.")], in: .top)
        }
    }

    @objc private func toggleUse() {
        let want = useBox.state == .on
        guard want else {
            cal.on = false
            changed()
            return
        }
        Task {
            // Only now does macOS ask (its own prompt, the first time).
            cal.on = await cal.requestEvents()
            changed()
        }
    }

    @objc private func toggleRemind() {
        let want = remindBox.state == .on
        Task {
            cal.remind = want ? (await reminder?.requestPermission() ?? false) : false
            if want, !cal.remind {
                UI.tell("Ollo can't show notifications", "Allow them in System Settings → Notifications → Ollo, then turn this on again.")
            }
            changed()
        }
    }

    private func changed() {
        reminder?.update()
        refresh()
    }
}

/// A checkbox that runs a closure with its new state.
@MainActor
private final class ClosureCheckbox: NSButton {
    private var run: ((Bool) -> Void)?

    convenience init(title: String, _ run: @escaping (Bool) -> Void) {
        self.init(checkboxWithTitle: title, target: nil, action: nil)
        self.run = run
        target = self
        action = #selector(fire)
    }

    @objc private func fire() { run?(state == .on) }
}

/// A scroll view's content that starts at the top.
private final class FlippedView: NSView {
    override var isFlipped: Bool { true }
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
            [UI.button("Show in Finder", self, #selector(showMeetings)), UI.button("Delete All…", self, #selector(deleteMeetings))])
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
            UI.note("Removes Ollo, its speech tools, logs, caches and settings from this Mac, its keys in the Keychain, and a notes repo token it saved, and moves the app to the Trash. You choose whether your meetings go too. Your notes folder and its git history, keys kept in your password manager, LM Studio's logs and your backups stay."),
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
        guard UI.confirm("Download the speech tools again?", "Ollo stops for a moment, downloads \(SpeechTools.plan.size(SpeechTools.plan.total)) from GitHub and ffmpeg.martin-riedl.de, checks every file against its pinned hash, and starts again. Your meetings aren't touched.", button: "Download Again", destructive: false) else { return }
        SpeechConsent.granted.store() // asked just now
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

    @objc private func deleteMeetings() {
        guard UI.confirm("Delete all your meetings?",
                         "Every recording, transcript and summary on this Mac (\(meetingsSize.stringValue)) is deleted. Your notes in \(Storage.notes.path) stay; Notes & Sync → Import from Notes brings the meetings back from them, without their audio.",
                         button: "Delete All Meetings") else { return }
        Task {
            await stopServer?()
            Storage.remove(Paths.data)
            refresh()
            onRestartServer?()
        }
    }

    @objc private func uninstall() {
        Task {
            let remote = await VaultGit.notes.remote()
            let saved = await VaultGit.notes.ownsCredential()
            let git = Storage.gitTokenOnUninstall(remote: remote, appSaved: saved).map { "\n\n" + $0 } ?? ""
            let keep = NSButton(checkboxWithTitle: "Also delete my meetings (\(meetingsSize.stringValue))", target: nil, action: nil)
            guard UI.confirm("Uninstall Ollo?",
                             """
                             Removed: the app, the speech tools (\(speechSize.stringValue)), the logs, the window's stored data and caches, and Ollo's settings and shortcuts. If Ollo turned off your server's sync job, it's turned back on.

                             \(Storage.keptOnUninstall(notes: Storage.notes.path))

                             \(Storage.keysOnUninstall(Keys.source))\(git)
                             """,
                             button: "Uninstall", accessory: keep) else { return }
            await stopServer?()
            await Storage.uninstall(deletingMeetings: keep.state == .on)
        }
    }

    @objc private func showMeetings() { Storage.reveal(Paths.data) }
    @objc private func showNotes() { Storage.reveal(Storage.notes) }
    @objc private func showLogs() { Storage.reveal(Paths.logs.appendingPathComponent("server.log")) }
    @objc private func openObsidian() { Storage.openNotesInObsidian() }

    @objc private func clearLogs() {
        Storage.clearLogs(in: Paths.logs)
        refresh()
    }
}
