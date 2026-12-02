import AppKit
import ServiceManagement

/// One process: the window (MainWindow), the menu bar item, the global shortcuts and ollo:// links, and in
/// "This Mac" mode the server (LocalServer) and the sync job (SyncJob). Closing the window leaves the menu bar item;
/// Quit ends everything, the server included.
@MainActor
final class AppDelegate: NSObject, NSApplicationDelegate, NSMenuDelegate, NSMenuItemValidation {
    private let main = MainWindow()
    /// The live panel: the server's live page, floating above the call (LivePanel).
    private let livePanel = LivePanel()
    private let server = LocalServer()
    private let sync = SyncJob()
    private let settings = SettingsWindow()
    private let acknowledgements = Acknowledgements()
    private let updater = Updater()
    private let reminder = RecordReminder(calendar: .shared)
    private var statusItem: NSStatusItem!
    private let recordItem = NSMenuItem(title: "Start Recording", action: #selector(menuRecord), keyEquivalent: "")
    private let noteItem = NSMenuItem(title: "Note at This Moment", action: #selector(menuNote), keyEquivalent: "")
    private let muteItem = NSMenuItem(title: "Mute Me", action: #selector(menuMute), keyEquivalent: "")
    private let panelItem = NSMenuItem(title: "Live Panel", action: #selector(menuLivePanel), keyEquivalent: "")
    private let whereItem = NSMenuItem(title: "", action: nil, keyEquivalent: "")
    private var recording = false
    private var muted = false
    private var connecting: Task<Void, Never>?
    /// Ollo is being started (or opened): the page's Reload waits for it instead of cutting it short.
    private var starting = false
    private var readyToQuit = false
    /// Whether this launch already said that a recording can't be transcribed without the speech tools.
    private var warnedNoSpeech = false

    func applicationDidFinishLaunching(_ notification: Notification) {
        // Run from its disk image or a translocated copy, it offers to move to Applications first.
        if AppLocation.offerMove() { return }
        Storage.secureFolders()
        SyncJob.refreshAgentScript()
        Config.migrateKeySettings()
        Keys.showFresh = { FreshKeysSheet.show($0) }
        NSApp.mainMenu = mainMenu()
        statusItem = NSStatusBar.system.statusItem(withLength: NSStatusItem.variableLength)
        statusItem.menu = statusMenu()
        updateIcon()

        HotKeys.shared.onCommand = { [weak self] in self?.perform($0) }
        if Flavor.shortcuts { HotKeys.shared.registerAll() }
        main.onReload = { [weak self] in self?.connect(restart: false) }
        main.onRecording = { [weak self] recording, muted in
            if recording, self?.recording == false {
                DispatchQueue.main.async { self?.warnNoSpeechTools() }
                // The meeting this recording is of, from the calendar (null when it's off or there's none).
                self?.main.sendCalendarNow(MeetingCalendar.shared.nowJSON())
            }
            self?.recording = recording
            self?.muted = muted
            self?.updateIcon()
            // Opens on a start, closes a minute after a stop (Settings → Recording); it sends the event itself.
            self?.livePanel.recordingChanged(recording)
        }
        livePanel.calendarNow = { MeetingCalendar.shared.nowJSON() }
        livePanel.onPageAction = { [weak self] in self?.pageAction($0) }
        livePanel.onSyncRequested = { [weak self] in self?.runSync() }
        livePanel.onOpenWindow = { [weak self] in self?.main.show() }
        Self.watch(server, main: main, sync: sync)
        // Back, and proven to be ours again (LocalServer.start): the page is loaded afresh and the sync job restarted.
        server.onRestarted = { [weak self] in self?.connect(restart: false) }
        server.onFailure = { [weak self] message, log in
            self?.sync.serverFailed()
            self?.main.showStatus("Ollo's server stopped.", detail: message, problem: true,
                                  buttons: [.init(id: "retry", title: "Try Again", primary: true), .init(id: "logs", title: "Show the Log")], log: log)
        }
        settings.updater = updater
        settings.onModeChange = { [weak self] in self?.switchMode(to: $0) }
        settings.onRestartServer = { [weak self] in self?.connect(restart: true) }
        settings.onDownloadSpeech = { [weak self] in self?.offerSpeechTools() }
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
        main.onPageShown = { [weak self] shown in
            self?.settings.pageShown = shown
            // A status page in the window (the server stopped): the panel's page and its key go too.
            if !shown { self?.livePanel.signOut() }
        }
        settings.onAutoSync = { [weak self] in self?.main.tell($0 ? .autosyncOn : .autosyncOff) }
        main.onVault = { [weak self] in self?.settings.vault = $0 }
        settings.onImportNotes = { [weak self] in
            SyncJob.forgetImports()
            self?.runSync()
        }
        main.onPageAction = { [weak self] in self?.pageAction($0) }
        main.onCalendarNow = { [weak self] in self?.main.sendCalendarNow(MeetingCalendar.shared.nowJSON()) }
        main.onReminders = { [weak self] request in
            Task {
                do {
                    let added = try await MeetingCalendar.shared.addReminders(request)
                    self?.main.sendRemindersDone(added: added, error: nil)
                } catch let failure as MeetingCalendar.RemindersFailure {
                    self?.main.sendRemindersDone(added: nil, error: failure.message)
                } catch {
                    self?.main.sendRemindersDone(added: nil, error: error.localizedDescription)
                }
            }
        }
        // Record on a calendar reminder: the window, then Record as its shortcut does (unless already recording).
        reminder.onRecord = { [weak self] in
            guard let self else { return }
            self.main.show()
            if !self.recording { self.perform(.record) }
        }
        reminder.onOpen = { [weak self] in self?.main.show() }
        settings.reminder = reminder
        reminder.update()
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

    /// The server stopped on its own: while it is down, nothing sends a key to its port, where something else could
    /// be answering meanwhile. The window shows the app's own status page at once (the server's page would keep
    /// asking with the user key), and the sync job waits.
    static func watch(_ server: LocalServer, main: MainWindow, sync: SyncJob) {
        server.onStopped = { [weak main, weak sync] in
            sync?.serverDown()
            main?.showStatus("Ollo's server stopped.", detail: "Starting it again…",
                             buttons: [.init(id: "logs", title: "Show the Log", later: true)])
        }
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
                let steps = ["Your key, \(Keys.from)", "Opening \(url.host ?? "your server")"]
                let wait: [MainWindow.StatusButton] = [.init(id: "settings", title: "Settings…", later: true)]
                main.showStatus("Opening Ollo…", steps: MainWindow.steps(steps, at: 0, note: Self.keyNote), buttons: wait)
                let key = try MainWindow.checkKey(try await Keys.read(.user), name: "user key")
                main.showStatus("Opening Ollo…", steps: MainWindow.steps(steps, at: 1), buttons: wait)
                load(server: url, userKey: key)
                startSync(server: url)
            case .local:
                // Each step shows in the window as it happens, so a slow one (a password manager waiting to be
                // unlocked, the server's first start) says what it is waiting for.
                let from = Keys.from
                let steps = ["Speech tools", "Your key, \(from)", "Your AI app", "The sync key, \(from)", "Ollo's server", "Opening Ollo"]
                let wait: [MainWindow.StatusButton] = [.init(id: "logs", title: "Show the Log", later: true),
                                                       .init(id: "settings", title: "Settings…", later: true)]
                func step(_ at: Int, _ note: String = "") {
                    main.showStatus("Starting Ollo…", steps: MainWindow.steps(steps, at: at, note: note), buttons: wait)
                }
                try await prepareSpeechTools()
                step(1, Self.keyNote)
                let user = try MainWindow.checkKey(try await Keys.read(.user), name: "user key")
                if restart || !server.isRunning {
                    step(2, "Looking for LM Studio or Ollama.")
                    await AIModels.findIfUnset()
                    try ModelPort.check(Config.modelURL ?? AIApp.lmStudio.base)
                    server.summaryPartChars = await summaryPartChars()
                    step(3, Self.keyNote)
                    let syncKey = try MainWindow.checkKey(try await Keys.read(.sync), name: "sync key")
                    server.cloudKey = await CloudKey.forServer()
                    step(4, "The first start after an update takes a little longer.")
                    await server.stop()
                    try Task.checkCancellation()
                    try await server.start(userKey: user, syncKey: syncKey)
                }
                step(5)
                load(server: server.url, userKey: user)
                if syncAllowed() { sync.start(url: Config.localURL) }
            }
            settings.showRun("Ollo is running, with its keys \(Keys.from).", working: false)
        } catch is CancellationError {
        } catch {
            showProblem(error)
            settings.showRun("Ollo couldn't start: its window says why, with what to do.", working: false)
        }
    }

    /// The page, in the window and in the live panel, both signed in with the key in memory (MainWindow.handOver).
    private func load(server url: URL, userKey: String) {
        main.load(server: url, userKey: userKey)
        livePanel.signIn(server: url, userKey: userKey)
    }

    /// The speech tools, on this Mac: downloaded only once someone said yes, asked the first time. Not Now starts
    /// Ollo without them (everything but transcription works).
    private func prepareSpeechTools() async throws {
        if let pinned = try? SpeechTools.pinned() { SpeechTools.prune(root: Paths.stt, pinned: pinned) }
        switch SpeechTools.next(ready: SpeechTools.ready(), consent: SpeechConsent.stored()) {
        case .ready:
            // Downloaded already, from before there was a question too: it never asks again.
            if SpeechConsent.stored() != .granted { SpeechConsent.granted.store() }
            return
        case .skip:
            return
        case .ask:
            guard SpeechDownloadQuestion.ask() else { return SpeechConsent.declined.store() }
            SpeechConsent.granted.store()
        case .download:
            break
        }
        let size = SpeechTools.plan.size(SpeechTools.plan.total)
        try await SpeechTools.install { [main] text, fraction in
            main.showStatus("Setting up Ollo on this Mac", detail: "Downloading the speech tools and models, once (\(size)). You can close this window: Ollo keeps going in the menu bar.\n\n" + text, progress: fraction)
        }
    }

    /// Asks about the speech tools again (Settings → AI Models, or a recording without them), and on Download,
    /// starts Ollo again, which downloads them.
    private func offerSpeechTools() {
        guard Config.mode == .local, !SpeechTools.ready(), SpeechDownloadQuestion.ask() else { return }
        SpeechConsent.granted.store()
        connect(restart: true)
    }

    /// A recording started on this Mac without the speech tools: says once per launch that it can't be
    /// transcribed until they're downloaded.
    private func warnNoSpeechTools() {
        guard Config.mode == .local, !SpeechTools.ready(), !warnedNoSpeech else { return }
        warnedNoSpeech = true
        let alert = NSAlert()
        alert.messageText = "Ollo can't transcribe yet"
        alert.informativeText = "Transcribing on this Mac needs the speech tools, which aren't downloaded. Download them now, or later in Settings → AI Models."
        alert.addButton(withTitle: "Download…")
        alert.addButton(withTitle: "Not Now")
        NSApp.activate()
        if alert.runModal() == .alertFirstButtonReturn { offerSpeechTools() }
    }

    /// What a key step may wait for, by where the keys come from.
    static var keyNote: String {
        switch Keys.source {
        case .command: "If your password manager asks, unlock it. Ollo waits up to a minute."
        case .keychain: "If macOS asks, allow Ollo to use its Keychain item."
        case .nothing: Config.mode == .remote ? "Ollo asks for your server's keys in a moment." : ""
        }
    }

    /// A server's sync job: the LaunchAgent when keys come from a command and one was set up (it gets the command),
    /// else the app's own.
    private func startSync(server url: URL) {
        let command = SyncJob.keyCommand(source: Keys.source, command: Config.keyCommand(.sync))
        if SyncJob.usesAgent(mode: .remote, keyCommand: command, agentInstalled: SyncJob.agentInstalled), let command {
            SyncJob.updateAgent(keyCommand: command)
        } else if syncAllowed() {
            sync.start(url: url)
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
        if let failure = error as? KeyCommand.Failure {
            main.showStatus("Ollo couldn't read its keys with your command.",
                            detail: "\(failure.message) Check the commands in Settings → General: Test runs each one.",
                            problem: true, buttons: [retry, .init(id: "settings", title: "Settings…")], log: failure.said)
        } else if let failure = error as? LocalServer.Failure {
            main.showStatus(title, detail: failure.message, problem: true,
                            buttons: [retry, .init(id: "settings", title: "Settings…"), .init(id: "logs", title: "Show the Log")], log: failure.log)
        } else if error is SpeechTools.Failure || (error as NSError).domain == NSURLErrorDomain {
            main.showStatus("Ollo couldn't download its speech tools.",
                            detail: "Ollo downloads its speech tools once, \(SpeechTools.plan.size(SpeechTools.plan.total)). Check that this Mac is online, then try again.",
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
        case .panel:
            livePanel.toggle()
        }
    }

    /// One run of the sync job now: the app's own when it runs one, else the LaunchAgent's (a server, keys from a
    /// command).
    private func runSync() {
        if sync.isActive { sync.runNow() } else { SyncJob.kickAgent() }
    }

    func application(_ application: NSApplication, open urls: [URL]) {
        for url in urls where url.scheme?.lowercased() == Flavor.scheme {
            let host = (url.host ?? "").lowercased()
            if host == "settings" {
                // ollo://settings, or ollo://settings/recording (general, recording, calendar, models, notes, shortcuts,
                // storage)
                let tabs: [String: SettingsWindow.Tab] = ["general": .general, "recording": .recording, "calendar": .calendar, "models": .models,
                                                          "notes": .notes, "shortcuts": .shortcuts, "storage": .storage]
                settings.show(tabs[url.pathComponents.dropFirst().first?.lowercased() ?? ""])
                continue
            }
            guard let command = Command(rawValue: host) else { continue }
            if Self.linkNeedsConfirmation(command), !confirmLink(command) { continue }
            perform(command)
        }
    }

    /// Whether a link's command asks first: one that starts or stops recording, mutes, or pushes notes, since any web
    /// page or app can open an ollo:// link, whatever app is in front. Shortcuts and menus never ask.
    static func linkNeedsConfirmation(_ command: Command) -> Bool {
        command == .record || command == .mute || command == .sync
    }

    private func confirmLink(_ command: Command) -> Bool {
        let alert = NSAlert()
        switch command {
        case .record:
            alert.messageText = recording ? "Stop recording?" : "Start recording?"
            alert.addButton(withTitle: recording ? "Stop Recording" : "Record")
        case .sync:
            alert.messageText = "Sync your notes now?"
            alert.addButton(withTitle: "Sync Now")
        default:
            alert.messageText = muted ? "Unmute your microphone?" : "Mute your microphone?"
            alert.addButton(withTitle: muted ? "Unmute" : "Mute")
        }
        alert.informativeText = "A link (\(command.link)) asked Ollo to do this. Links can come from any app or web page, so Ollo asks each time; shortcuts set in Ollo's Settings and its menus never ask."
        alert.addButton(withTitle: "Cancel")
        NSApp.activate()
        return alert.runModal() == .alertFirstButtonReturn
    }

    @objc private func menuOpen() { main.show() }
    @objc private func menuRecord() { perform(.record) }
    @objc private func menuNote() { perform(.note) }
    @objc private func menuMute() { perform(.mute) }
    @objc private func menuSync() { perform(.sync) }
    @objc private func menuLivePanel() { perform(.panel) }
    @objc private func menuSettings() { settings.show() }
    @objc private func menuSetup() { main.open(.setup) }
    @objc private func menuCorrections() { main.open(.corrections) }
    @objc private func reload() { main.reload() }
    @objc private func menuAcknowledgements() { acknowledgements.show() }
    @objc private func menuCheckForUpdates() { updater.checkForUpdates() }

    /// The page in your browser, signed in with a one-time code from the server (BrowserHandoff), never the key
    /// itself; without a code the page asks for the key.
    @objc private func openInBrowser() {
        guard let url = Config.pageURL else { return }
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

    /// The Window menu's Live Panel is ticked while the panel is up; the other items are always on.
    func validateMenuItem(_ item: NSMenuItem) -> Bool {
        if item.action == #selector(menuLivePanel) { item.state = livePanel.isVisible ? .on : .off }
        return true
    }

    func menuNeedsUpdate(_ menu: NSMenu) {
        noteItem.isEnabled = recording
        muteItem.isEnabled = recording
        panelItem.state = livePanel.isVisible ? .on : .off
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
            recordItem, noteItem, muteItem, panelItem,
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
        let windowMenu = [
            item("Minimize", #selector(NSWindow.performMiniaturize(_:)), "m"),
            item("Zoom", #selector(NSWindow.performZoom(_:)), ""),
            item("Close", #selector(NSWindow.performClose(_:)), "w"),
            .separator(),
            item("Live Panel", #selector(menuLivePanel), "l", [.command, .option], target: self),
        ]
        submenu("Window", windowMenu)
        submenu("Help", [
            item("Setup Checklist", #selector(menuSetup), "", target: self),
            item("Word Corrections", #selector(menuCorrections), "", target: self),
        ])
        return bar
    }
}
