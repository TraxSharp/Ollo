import AppKit
import ServiceManagement

/// One process: the window (MainWindow), the menu bar item, the global shortcuts and ollo:// links, and in
/// "This Mac" mode the server (LocalServer) and the sync job (SyncJob). Closing the window leaves the menu bar item;
/// Quit ends everything, the server included.
@MainActor
final class AppDelegate: NSObject, NSApplicationDelegate, NSMenuDelegate {
    private let main = MainWindow()
    private let server = LocalServer()
    private let sync = SyncJob()
    private let settings = SettingsWindow()
    private var statusItem: NSStatusItem!
    private let recordItem = NSMenuItem(title: "Start Recording", action: #selector(menuRecord), keyEquivalent: "")
    private let noteItem = NSMenuItem(title: "Note at This Moment", action: #selector(menuNote), keyEquivalent: "")
    private let muteItem = NSMenuItem(title: "Mute Me", action: #selector(menuMute), keyEquivalent: "")
    private let whereItem = NSMenuItem(title: "", action: nil, keyEquivalent: "")
    private var recording = false
    private var muted = false
    private var connecting: Task<Void, Never>?
    private var readyToQuit = false

    func applicationDidFinishLaunching(_ notification: Notification) {
        NSApp.mainMenu = mainMenu()
        statusItem = NSStatusBar.system.statusItem(withLength: NSStatusItem.variableLength)
        statusItem.menu = statusMenu()
        updateIcon()

        HotKeys.shared.onCommand = { [weak self] in self?.perform($0) }
        HotKeys.shared.registerAll()
        main.onReload = { [weak self] in self?.connect(restart: false) }
        main.onRecording = { [weak self] recording, muted in
            self?.recording = recording
            self?.muted = muted
            self?.updateIcon()
        }
        server.onFailure = { [weak self] message in
            self?.main.showStatus("Ollo's server stopped.", detail: message, problem: true)
        }
        settings.onModeChange = { [weak self] in self?.switchMode(to: $0) }
        settings.onRestartServer = { [weak self] in self?.connect(restart: true) }

        guard Config.mode != nil || Config.chooseMode() != nil else { NSApp.terminate(nil); return }
        // Opened at login: just the menu bar item. Opened by hand: the window too.
        if SMAppService.mainApp.status == .enabled && launchedAtLogin() {
            NSApp.setActivationPolicy(.accessory)
        } else {
            main.show()
        }
        connect(restart: false)
    }

    // MARK: Connecting

    /// Shows the page for the current mode: with a server, its page; on this Mac, the speech tools (downloaded the
    /// first time), then the server, then its page. `restart` restarts a running server (after a settings change).
    private func connect(restart: Bool) {
        connecting?.cancel()
        connecting = Task { await run(restart: restart) }
    }

    private func run(restart: Bool) async {
        whereItem.title = Config.mode == .local ? "Running on this Mac" : "Server: \(Config.serverURL?.host ?? "not set")"
        do {
            switch Config.mode ?? .local {
            case .remote:
                sync.stop()
                guard let url = Config.serverURL ?? Config.askForServer() else {
                    return main.showStatus("No server is set.", detail: "Choose one in Settings (⌘,).", problem: true)
                }
                main.showStatus("Opening Ollo…")
                let key = try MainWindow.checkKey(try await OnePassword.read(Config.userKeyRef), ref: Config.userKeyRef)
                main.load(server: url, userKey: key)
            case .local:
                if !SpeechTools.ready() {
                    try await SpeechTools.install { [main] text, fraction in
                        main.showStatus("Setting up Ollo on this Mac", detail: "Downloading the speech tools and models, once.\n\n" + text, progress: fraction)
                    }
                }
                let user = try MainWindow.checkKey(try await OnePassword.read(Config.userKeyRef), ref: Config.userKeyRef)
                if restart || !server.isRunning {
                    main.showStatus("Starting Ollo…")
                    let syncKey = try MainWindow.checkKey(try await OnePassword.read(Config.syncKeyRef), ref: Config.syncKeyRef)
                    await server.stop()
                    try await server.start(userKey: user, syncKey: syncKey)
                }
                main.load(server: server.url, userKey: user)
                if syncAllowed() { sync.start() }
            }
        } catch is CancellationError {
        } catch {
            main.showStatus(Config.mode == .local ? "Ollo couldn't start on this Mac." : "Ollo couldn't open.",
                            detail: error.localizedDescription, problem: true)
        }
    }

    /// On this Mac the app syncs the inbox and notes itself. If the sync job for a server is still on, the two would
    /// send the same recordings and notes to different places, so it is turned off first (with the person's say-so).
    private func syncAllowed() -> Bool {
        guard SyncJob.agentLoaded else { return true }
        if UserDefaults.standard.bool(forKey: "KeepSyncAgent") { return false }
        let alert = NSAlert()
        alert.messageText = "Turn off the sync job for your server?"
        alert.informativeText = """
        Your Mac's sync job (\(SyncJob.label)) is still sending your inbox and notes to \(Config.syncJobServer?.host ?? "your server"). \
        With Ollo on this Mac, the app does that itself. Running both would split your recordings and notes between the two.

        It is turned back on if you switch Ollo to a server. Its files stay where they are.
        """
        alert.addButton(withTitle: "Turn It Off")
        alert.addButton(withTitle: "Leave It On")
        NSApp.activate()
        if alert.runModal() == .alertFirstButtonReturn {
            SyncJob.disableAgent()
            UserDefaults.standard.set(true, forKey: "TurnedOffSyncAgent")
            return true
        }
        UserDefaults.standard.set(true, forKey: "KeepSyncAgent")
        return false
    }

    private func switchMode(to mode: Mode) {
        guard mode != Config.mode || mode == .remote else { return }
        Config.mode = mode
        UserDefaults.standard.removeObject(forKey: "KeepSyncAgent")
        connecting?.cancel()
        connecting = Task {
            if mode == .remote {
                sync.stop()
                await server.stop()
                if UserDefaults.standard.bool(forKey: "TurnedOffSyncAgent") {
                    SyncJob.enableAgent()
                    UserDefaults.standard.removeObject(forKey: "TurnedOffSyncAgent")
                }
            }
            await run(restart: true)
        }
    }

    // MARK: Commands (global shortcuts, ollo:// links, the menus)

    func perform(_ command: Command) {
        switch command {
        case .open:
            if main.isVisible && NSApp.isActive { main.hide() } else { main.show() }
        case .search, .ask, .note:
            main.show() // these need the window: a box to type in
            main.send(command)
        case .record, .mute:
            main.send(command)
        case .sync:
            main.send(command)
            if Config.mode == .local {
                Task { try? await Task.sleep(for: .seconds(1.5)); sync.runNow() }
            }
        }
    }

    func application(_ application: NSApplication, open urls: [URL]) {
        for url in urls where url.scheme?.lowercased() == "ollo" {
            if let command = Command(rawValue: (url.host ?? "").lowercased()) { perform(command) }
        }
    }

    @objc private func menuOpen() { main.show() }
    @objc private func menuRecord() { perform(.record) }
    @objc private func menuNote() { perform(.note) }
    @objc private func menuMute() { perform(.mute) }
    @objc private func menuSync() { perform(.sync) }
    @objc private func menuSettings() { settings.show() }
    @objc private func reload() { main.reload() }

    @objc private func openInBrowser() {
        if let url = Config.pageURL { NSWorkspace.shared.open(url) }
    }

    private func updateIcon() {
        let image: NSImage?
        if recording {
            let config = NSImage.SymbolConfiguration(paletteColors: [muted ? .systemOrange : .systemRed])
            image = NSImage(systemSymbolName: muted ? "mic.slash.circle.fill" : "record.circle.fill",
                            accessibilityDescription: muted ? "Ollo: recording, muted" : "Ollo: recording")?
                .withSymbolConfiguration(config)
        } else {
            image = Bundle.main.url(forResource: "MenuBar", withExtension: "svg").flatMap(NSImage.init(contentsOf:))
                ?? NSImage(systemSymbolName: "waveform", accessibilityDescription: "Ollo")
            image?.isTemplate = true // drawn in the menu bar's own color, light or dark
            image?.accessibilityDescription = "Ollo"
        }
        image?.size = NSSize(width: 18, height: 18)
        statusItem.button?.image = image
        recordItem.title = recording ? "Stop Recording" : "Start Recording"
        muteItem.title = muted ? "Unmute Me" : "Mute Me"
    }

    func menuNeedsUpdate(_ menu: NSMenu) {
        noteItem.isEnabled = recording
        muteItem.isEnabled = recording
    }

    // MARK: Quitting

    func applicationShouldTerminate(_ sender: NSApplication) -> NSApplication.TerminateReply {
        if readyToQuit { return .terminateNow }
        if recording {
            let alert = NSAlert()
            alert.messageText = "A recording is going."
            alert.informativeText = "Quitting stops it. Stop the recording first to keep it."
            alert.addButton(withTitle: "Cancel")
            alert.addButton(withTitle: "Quit Anyway")
            NSApp.activate()
            if alert.runModal() == .alertFirstButtonReturn { return .terminateCancel }
        }
        guard server.isRunning else { return .terminateNow }
        sync.stop()
        Task {
            await server.stop()
            readyToQuit = true
            NSApp.reply(toApplicationShouldTerminate: true)
        }
        return .terminateLater
    }

    func applicationShouldTerminateAfterLastWindowClosed(_ sender: NSApplication) -> Bool { false }

    /// Clicking the Dock icon (or opening the app again) brings the window back.
    func applicationShouldHandleReopen(_ sender: NSApplication, hasVisibleWindows flag: Bool) -> Bool {
        main.show()
        return true
    }

    private func launchedAtLogin() -> Bool {
        guard let event = NSAppleEventManager.shared().currentAppleEvent else { return false }
        return event.eventID == kAEOpenApplication
            && event.paramDescriptor(forKeyword: keyAEPropData)?.enumCodeValue == keyAELaunchedAsLogInItem
    }

    // MARK: Menus

    private func statusMenu() -> NSMenu {
        let menu = NSMenu()
        menu.delegate = self
        menu.autoenablesItems = false
        whereItem.isEnabled = false
        let items: [NSMenuItem] = [
            NSMenuItem(title: "Open Ollo", action: #selector(menuOpen), keyEquivalent: ""),
            .separator(),
            recordItem, noteItem, muteItem,
            NSMenuItem(title: "Sync Notes Now", action: #selector(menuSync), keyEquivalent: ""),
            .separator(),
            whereItem,
            NSMenuItem(title: "Open in Browser", action: #selector(openInBrowser), keyEquivalent: ""),
            NSMenuItem(title: "Settings…", action: #selector(menuSettings), keyEquivalent: ","),
            .separator(),
            NSMenuItem(title: "Quit Ollo", action: #selector(NSApplication.terminate(_:)), keyEquivalent: "q"),
        ]
        for item in items {
            if item.action != nil && item.action != #selector(NSApplication.terminate(_:)) { item.target = self }
            menu.addItem(item)
        }
        return menu
    }

    /// The menu bar the window needs: without Edit, ⌘C and ⌘V don't reach the page.
    private func mainMenu() -> NSMenu {
        let bar = NSMenu()
        func submenu(_ title: String, _ items: [NSMenuItem]) {
            let holder = NSMenuItem(title: title, action: nil, keyEquivalent: "")
            let menu = NSMenu(title: title)
            items.forEach(menu.addItem)
            holder.submenu = menu
            bar.addItem(holder)
        }
        func item(_ title: String, _ action: Selector?, _ key: String, _ modifiers: NSEvent.ModifierFlags = .command, target: AnyObject? = nil) -> NSMenuItem {
            let i = NSMenuItem(title: title, action: action, keyEquivalent: key)
            i.keyEquivalentModifierMask = modifiers
            i.target = target
            return i
        }
        submenu("Ollo", [
            item("About Ollo", #selector(NSApplication.orderFrontStandardAboutPanel(_:)), ""),
            .separator(),
            item("Settings…", #selector(menuSettings), ",", target: self),
            .separator(),
            item("Hide Ollo", #selector(NSApplication.hide(_:)), "h"),
            item("Hide Others", #selector(NSApplication.hideOtherApplications(_:)), "h", [.command, .option]),
            .separator(),
            item("Quit Ollo", #selector(NSApplication.terminate(_:)), "q"),
        ])
        submenu("Edit", [
            item("Undo", Selector(("undo:")), "z"),
            item("Redo", Selector(("redo:")), "z", [.command, .shift]),
            .separator(),
            item("Cut", #selector(NSText.cut(_:)), "x"),
            item("Copy", #selector(NSText.copy(_:)), "c"),
            item("Paste", #selector(NSText.paste(_:)), "v"),
            item("Select All", #selector(NSText.selectAll(_:)), "a"),
        ])
        submenu("View", [
            item("Reload", #selector(reload), "r", target: self),
            item("Open in Browser", #selector(openInBrowser), "", target: self),
            .separator(),
            item("Enter Full Screen", #selector(NSWindow.toggleFullScreen(_:)), "f", [.command, .control]),
        ])
        submenu("Window", [
            item("Minimize", #selector(NSWindow.performMiniaturize(_:)), "m"),
            item("Zoom", #selector(NSWindow.performZoom(_:)), ""),
            item("Close", #selector(NSWindow.performClose(_:)), "w"),
        ])
        return bar
    }
}
