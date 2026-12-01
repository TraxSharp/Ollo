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
    private let acknowledgements = Acknowledgements()
    private let updater = Updater()
    private var statusItem: NSStatusItem!
    private let recordItem = NSMenuItem(title: "Start Recording", action: #selector(menuRecord), keyEquivalent: "")
    private let noteItem = NSMenuItem(title: "Note at This Moment", action: #selector(menuNote), keyEquivalent: "")
    private let muteItem = NSMenuItem(title: "Mute Me", action: #selector(menuMute), keyEquivalent: "")
    private let whereItem = NSMenuItem(title: "", action: nil, keyEquivalent: "")
    private var recording = false
    private var muted = false
    private var connecting: Task<Void, Never>?
    /// Ollo is being started (or opened): the page's Reload waits for it instead of cutting it short.
    private var starting = false
    private var readyToQuit = false
    /// When Ollo last came to the front (nil while it isn't): a link that records asks first unless it was.
    private var activeSince: Date?

    func applicationDidBecomeActive(_ notification: Notification) { activeSince = Date() }
    func applicationDidResignActive(_ notification: Notification) { activeSince = nil }

    func applicationDidFinishLaunching(_ notification: Notification) {
        // Run from its disk image or a translocated copy, it offers to move to Applications first.
        if AppLocation.offerMove() { return }
        SyncJob.refreshAgentScript()
        // Everyone who used Ollo before there was a choice kept the keys in 1Password: they stay there.
        if let earlier = Config.earlierSource(chosen: Config.keySource, mode: Config.mode, hasKeyRefs: Config.userKeyRef != nil) {
            Config.keySource = earlier
        }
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
        // While the server is down, nothing sends a key to its port: the sync job waits until it is back.
        server.onStopped = { [weak self] in self?.sync.serverDown() }
        server.onRestarted = { [weak self] in self?.sync.serverUp() }
        server.onFailure = { [weak self] message, log in
            self?.sync.serverFailed()
            self?.main.showStatus("Ollo's server stopped.", detail: message, problem: true,
                                  buttons: [.init(id: "retry", title: "Try Again", primary: true), .init(id: "logs", title: "Show the Log")], log: log)
        }
        settings.updater = updater
        settings.onModeChange = { [weak self] in self?.switchMode(to: $0) }
        settings.onRestartServer = { [weak self] in self?.connect(restart: true) }
        settings.stopServer = { [weak self] in
            self?.connecting?.cancel()
            self?.sync.stop()
            await self?.server.stop()
        }
        settings.onOpen = { [weak self] in self?.main.open($0) }
        settings.onRecordingChange = { [weak self] in self?.main.sendRecordingChoice() }
        // Sync now goes through the page, which asks the server for it; the job runs once the server has the request.
        settings.onSyncNow = { [weak self] in self?.main.send(.sync) }
        main.onSyncRequested = { [weak self] in self?.runSync() }
        main.onPageShown = { [weak self] in self?.settings.pageShown = $0 }
        settings.onAutoSync = { [weak self] in self?.main.tell($0 ? .autosyncOn : .autosyncOff) }
        main.onVault = { [weak self] in self?.settings.vault = $0 }
        settings.onImportNotes = { [weak self] in
            SyncJob.forgetImports()
            self?.runSync()
        }
        main.onPageAction = { [weak self] in self?.pageAction($0) }
        main.onStatusAction = { [weak self] in self?.statusAction($0) }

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
        starting = true
        settings.showRun(restart ? "Restarting Ollo…" : "Opening Ollo…", working: true)
        defer { starting = false }
        do {
            switch Config.mode ?? .local {
            case .remote:
                sync.stop()
                guard let url = Config.serverURL ?? Config.askForServer() else {
                    return main.showStatus("No server is set.", detail: "Choose your Ollo server in Settings.", problem: true,
                                           buttons: [.init(id: "settings", title: "Settings…", primary: true)])
                }
                let steps = ["Your key, \(Keys.source.from)", "Opening \(url.host ?? "your server")"]
                let wait: [MainWindow.StatusButton] = [.init(id: "settings", title: "Settings…", later: true)]
                main.showStatus("Opening Ollo…", steps: MainWindow.steps(steps, at: 0, note: Self.keyNote), buttons: wait)
                let key = try MainWindow.checkKey(try await Keys.read(.user), name: "user key")
                main.showStatus("Opening Ollo…", steps: MainWindow.steps(steps, at: 1), buttons: wait)
                main.load(server: url, userKey: key)
                // With 1Password, the server's sync job is the LaunchAgent (it reads the key itself). Otherwise the
                // app runs it, handing it the key.
                if Keys.source != .onePassword, syncAllowed() { sync.start(url: url) }
            case .local:
                // Each step shows in the window as it happens, so a slow one (1Password waiting for approval, the
                // server's first start) says what it is waiting for.
                let from = Keys.source.from
                let steps = ["Speech tools", "Your key, \(from)", "Your AI app", "The sync key, \(from)", "Ollo's server", "Opening Ollo"]
                let wait: [MainWindow.StatusButton] = [.init(id: "logs", title: "Show the Log", later: true),
                                                       .init(id: "settings", title: "Settings…", later: true)]
                func step(_ at: Int, _ note: String = "") {
                    main.showStatus("Starting Ollo…", steps: MainWindow.steps(steps, at: at, note: note), buttons: wait)
                }
                if !SpeechTools.ready() {
                    try await SpeechTools.install { [main] text, fraction in
                        main.showStatus("Setting up Ollo on this Mac", detail: "Downloading the speech tools and models, once (about 700 MB). You can close this window: Ollo keeps going in the menu bar.\n\n" + text, progress: fraction)
                    }
                }
                step(1, Self.keyNote)
                let user = try MainWindow.checkKey(try await Keys.read(.user), name: "user key")
                if restart || !server.isRunning {
                    step(2, "Looking for LM Studio or Ollama.")
                    await AIModels.findIfUnset()
                    server.summaryPartChars = await summaryPartChars()
                    step(3, Self.keyNote)
                    let syncKey = try MainWindow.checkKey(try await Keys.read(.sync), name: "sync key")
                    step(4, "The first start after an update takes a little longer.")
                    await server.stop()
                    try Task.checkCancellation()
                    try await server.start(userKey: user, syncKey: syncKey)
                }
                step(5)
                main.load(server: server.url, userKey: user)
                if syncAllowed() { sync.start(url: Config.localURL) }
            }
            settings.showRun("Ollo is running, with its keys \(Keys.source.from).", working: false)
        } catch is CancellationError {
        } catch {
            showProblem(error)
            settings.showRun("Ollo couldn't start: its window says why, with what to do.", working: false)
        }
    }

    static let approveNote = "If 1Password asks, allow Ollo. It waits until you do."

    /// What a key step may wait for, by where the keys come from.
    static var keyNote: String {
        switch Keys.source {
        case .onePassword: approveNote
        case .keychain: "If macOS asks, allow Ollo to use its Keychain item."
        case .ask: "Ollo asks for your server's keys in a moment."
        case .fresh: ""
        }
    }

    /// What went wrong, in words, with the buttons that fix it.
    private func showProblem(_ error: Error) {
        let retry = MainWindow.StatusButton(id: "retry", title: "Try Again", primary: true)
        let title = Config.mode == .local ? "Ollo couldn't start on this Mac." : "Ollo couldn't open."
        if let failure = error as? Keys.Failure {
            main.showStatus(failure.cancelled ? "Ollo needs your server's keys." : title, detail: failure.message, problem: true,
                            buttons: [.init(id: "retry", title: failure.cancelled ? "Enter the Keys…" : "Try Again", primary: true),
                                      .init(id: "settings", title: "Settings…")])
            return
        }
        if let op = error as? OnePassword.Failure {
            let userRef = Config.userKeyRef ?? "", syncRef = Config.syncKeyRef ?? ""
            let vault = userRef.replacingOccurrences(of: "op://", with: "").split(separator: "/").first.map(String.init) ?? "your vault"
            switch op.kind {
            case .notInstalled:
                main.showStatus("Ollo needs 1Password's command-line tool.", detail: op.message, problem: true,
                                buttons: [.init(id: "get-op", title: "How to Install It", primary: true), .init(id: "retry", title: "Try Again")])
            case .missingItem where Config.mode == .local:
                main.showStatus("Ollo needs two keys in 1Password.",
                                detail: "\(op.message) Ollo keeps its keys in 1Password and nowhere else. On this Mac they can be any random keys, so 1Password can make them now: “\(OnePassword.itemName(userRef))” and “\(OnePassword.itemName(syncRef))”, in your vault “\(vault)”.",
                                problem: true,
                                buttons: [.init(id: "create-keys", title: "Create the Keys in 1Password", primary: true), .init(id: "retry", title: "Try Again")],
                                log: op.said)
            case .missingItem:
                main.showStatus("Ollo needs your user key in 1Password.",
                                detail: "\(op.message) Your server's user key came from whoever set the server up (its setup printed it). Save it in 1Password as a password item named “\(OnePassword.itemName(userRef))” in the vault “\(vault)”, then try again.",
                                problem: true, buttons: [retry, .init(id: "settings", title: "Settings…")], log: op.said)
            case .other:
                main.showStatus(title, detail: op.message, problem: true, buttons: [retry], log: op.said)
            }
        } else if let failure = error as? LocalServer.Failure {
            main.showStatus(title, detail: failure.message, problem: true,
                            buttons: [retry, .init(id: "settings", title: "Settings…"), .init(id: "logs", title: "Show the Log")], log: failure.log)
        } else if error is SpeechTools.Failure || (error as NSError).domain == NSURLErrorDomain {
            main.showStatus("Ollo couldn't download its speech tools.",
                            detail: "Ollo downloads its speech tools once, about 700 MB. Check that this Mac is online, then try again.",
                            problem: true, buttons: [retry], log: error.localizedDescription)
        } else {
            main.showStatus(title, detail: error.localizedDescription, problem: true, buttons: [retry, .init(id: "settings", title: "Settings…")])
        }
    }

    private func statusAction(_ id: String) {
        switch id {
        case "retry": connect(restart: false)
        case "settings": settings.show(.general)
        case "logs": Storage.reveal(Paths.logs.appendingPathComponent("server.log"))
        case "get-op": NSWorkspace.shared.open(URL(string: "https://developer.1password.com/docs/cli/get-started/")!)
        case "create-keys":
            main.showStatus("Creating the keys in 1Password…", detail: "1Password may ask you to approve Ollo.")
            Task {
                do {
                    for ref in [Config.userKeyRef, Config.syncKeyRef].compactMap({ $0 }) {
                        do {
                            _ = try await OnePassword.read(ref) // already there: left as it is
                        } catch let e as OnePassword.Failure where e.kind == .missingItem {
                            try await OnePassword.create(ref)
                        }
                    }
                    connect(restart: true)
                } catch {
                    showProblem(error)
                }
            }
        default: break
        }
    }

    private func pageAction(_ action: PageAction) {
        switch action {
        case .settingsGeneral: settings.show(.general)
        case .settingsModels: settings.show(.models)
        case .settingsStorage: settings.show(.storage)
        case .privacyMicrophone:
            NSWorkspace.shared.open(URL(string: "x-apple.systempreferences:com.apple.preference.security?Privacy_Microphone")!)
        case .reload:
            if !starting { connect(restart: false) }
        case .settingsRecording:
            settings.show(.recording)
        case .settingsNotes:
            settings.show(.notes)
        case .privacyAudio:
            // "Screen & System Audio Recording", where "System Audio Recording Only" lists Ollo once it has asked.
            NSWorkspace.shared.open(URL(string: "x-apple.systempreferences:com.apple.preference.security?Privacy_ScreenCapture")!)
        case .audioAllow:
            SystemAudio.askPermission()
        case .audioMidi:
            if let url = NSWorkspace.shared.urlForApplication(withBundleIdentifier: "com.apple.audio.AudioMIDISetup") {
                NSWorkspace.shared.openApplication(at: url, configuration: .init())
            }
        case .notesReveal: Storage.reveal(Storage.notes)
        case .notesObsidian: Storage.openNotesInObsidian()
        }
    }

    /// How much transcript the server sends the model at once: as much as the model is loaded with room for.
    private func summaryPartChars() async -> Int? {
        // Loaded only while it's needed, the server loads it with room for long meetings itself.
        if Config.modelOnDemand { return AIModels.partChars(context: AIModels.neededContext) }
        guard let base = Config.modelURL, let model = Config.model else { return nil }
        let status = await AIModels.status(base)
        guard let context = status.chat.first(where: { $0.id == model })?.context else { return nil }
        return AIModels.partChars(context: context)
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
            main.send(command) // the page posts syncRequested once the server has it: runSync
        }
    }

    /// One run of the sync job now: the app's own when it runs one (this Mac, or a server's keys not in
    /// 1Password), else the LaunchAgent's.
    private func runSync() {
        if sync.isActive { sync.runNow() } else { SyncJob.kickAgent() }
    }

    func application(_ application: NSApplication, open urls: [URL]) {
        for url in urls where url.scheme?.lowercased() == "ollo" {
            let host = (url.host ?? "").lowercased()
            if host == "settings" {
                // ollo://settings, or ollo://settings/recording (general, recording, models, notes, shortcuts, storage)
                let tabs: [String: SettingsWindow.Tab] = ["general": .general, "recording": .recording, "models": .models,
                                                          "notes": .notes, "shortcuts": .shortcuts, "storage": .storage]
                settings.show(tabs[url.pathComponents.dropFirst().first?.lowercased() ?? ""])
                continue
            }
            guard let command = Command(rawValue: host) else { continue }
            if Self.linkNeedsConfirmation(command, activeSince: activeSince, now: Date()), !confirmLink(command) { continue }
            perform(command)
        }
    }

    /// Whether a link's command asks first: one that starts or stops recording (or muting) when Ollo wasn't
    /// already in front, since any web page or app can open an ollo:// link. Opening the link may itself bring
    /// Ollo to the front, so being in front for under two seconds doesn't count. Shortcuts and menus never ask.
    static func linkNeedsConfirmation(_ command: Command, activeSince: Date?, now: Date) -> Bool {
        guard command == .record || command == .mute else { return false }
        guard let activeSince else { return true }
        return now.timeIntervalSince(activeSince) < 2
    }

    private func confirmLink(_ command: Command) -> Bool {
        let alert = NSAlert()
        switch command {
        case .record:
            alert.messageText = recording ? "Stop recording?" : "Start recording?"
            alert.addButton(withTitle: recording ? "Stop Recording" : "Record")
        default:
            alert.messageText = muted ? "Unmute your microphone?" : "Mute your microphone?"
            alert.addButton(withTitle: muted ? "Unmute" : "Mute")
        }
        alert.informativeText = "A link (\(command.link)) asked Ollo to do this. Shortcuts set in Ollo's Settings never ask."
        alert.addButton(withTitle: "Cancel")
        NSApp.activate()
        return alert.runModal() == .alertFirstButtonReturn
    }

    @objc private func menuOpen() { main.show() }
    @objc private func menuRecord() { perform(.record) }
    @objc private func menuNote() { perform(.note) }
    @objc private func menuMute() { perform(.mute) }
    @objc private func menuSync() { perform(.sync) }
    @objc private func menuSettings() { settings.show() }
    @objc private func menuSetup() { main.open(.setup) }
    @objc private func menuCorrections() { main.open(.corrections) }
    @objc private func reload() { main.reload() }
    @objc private func menuAcknowledgements() { acknowledgements.show() }
    @objc private func menuCheckForUpdates() { updater.checkForUpdates() }

    /// The page in your browser. With keys nobody saw (made fresh, or in the Keychain) the browser is signed in with
    /// a one-time code from the server (BrowserHandoff), never the key itself; without a code the page asks for the
    /// key. With 1Password, the browser asks for the key as before.
    @objc private func openInBrowser() {
        guard let url = Config.pageURL else { return }
        guard Keys.source != .onePassword else { NSWorkspace.shared.open(BrowserHandoff.page(url, code: nil)); return }
        Task {
            var code: String?
            if let key = try? await Keys.read(.user) { code = await BrowserHandoff.mint(server: url, userKey: key) }
            NSWorkspace.shared.open(BrowserHandoff.page(url, code: code))
        }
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
            NSMenuItem(title: "Check for Updates…", action: #selector(menuCheckForUpdates), keyEquivalent: ""),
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
            item("Acknowledgements", #selector(menuAcknowledgements), "", target: self),
            item("Check for Updates…", #selector(menuCheckForUpdates), "", target: self),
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
        submenu("Help", [
            item("Setup Checklist", #selector(menuSetup), "", target: self),
            item("Word Corrections", #selector(menuCorrections), "", target: self),
        ])
        return bar
    }
}
