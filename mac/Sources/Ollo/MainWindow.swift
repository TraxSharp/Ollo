import AppKit
import UniformTypeIdentifiers
import WebKit

/// The page, served by the Ollo server, in a window of its own. Closing the window only hides it: the page keeps
/// running (a recording in progress goes on, and the app's commands still reach it) and the app stays in the menu bar.
@MainActor
final class MainWindow: NSObject, NSWindowDelegate, WKNavigationDelegate, WKUIDelegate, WKDownloadDelegate, WKScriptMessageHandler,
    @preconcurrency NSSharingServicePickerDelegate {
    /// The server whose page is shown; nil while a status page is.
    private(set) var server: URL?
    private(set) var window: NSWindow!
    private var web: WKWebView!
    private var statusShown = false
    /// The status page's latest state, run again once the page has loaded: one sent while it was loading is lost.
    private var statusCall = ""
    /// View → Reload: the app reads the key again and calls load(server:userKey:).
    var onReload: (() -> Void)?
    /// The page reports whether it is recording (and muted), for the menu bar item.
    var onRecording: ((Bool, Bool) -> Void)?

    override init() {
        super.init()
        let config = WKWebViewConfiguration()
        config.mediaTypesRequiringUserActionForPlayback = []
        config.userContentController.add(WeakHandler(self), name: "ollo")
        web = WKWebView(frame: .zero, configuration: config)
        web.navigationDelegate = self
        web.uiDelegate = self
        web.allowsBackForwardNavigationGestures = false
        web.setValue(false, forKey: "drawsBackground") // no white flash before the page's own background

        window = NSWindow(contentRect: NSRect(x: 0, y: 0, width: 1280, height: 820),
                          styleMask: [.titled, .closable, .miniaturizable, .resizable, .fullSizeContentView],
                          backing: .buffered, defer: false)
        window.title = Flavor.name
        window.minSize = NSSize(width: 720, height: 480)
        window.isReleasedWhenClosed = false
        window.delegate = self
        window.contentView = web
        window.center()
        window.setFrameAutosaveName("OlloMain")
        window.tabbingMode = .disallowed
    }

    // MARK: Showing and hiding

    func show() {
        NSApp.setActivationPolicy(.regular) // a Dock icon while the window is open, as Tailscale's app does
        window.makeKeyAndOrderFront(nil)
        NSApp.activate()
    }

    func hide() {
        window.orderOut(nil)
        NSApp.setActivationPolicy(.accessory)
    }

    var isVisible: Bool { window.isVisible }

    func windowShouldClose(_ sender: NSWindow) -> Bool {
        sender.orderOut(nil)
        NSApp.setActivationPolicy(.accessory) // back to the menu bar only
        return false
    }

    // MARK: Loading, with the user key from where the app keeps it

    /// Shows the page of `server`, handing it the user key (read by the app from its key source, Keys) in memory.
    func load(server: URL, userKey: String) {
        self.server = server
        statusShown = false
        onPageShown?(true)
        let scripts = web.configuration.userContentController
        scripts.removeAllUserScripts()
        scripts.addUserScript(WKUserScript(source: Self.handOver(userKey), injectionTime: .atDocumentStart, forMainFrameOnly: true))
        // After an update, the page cached by the version before is emptied first (PageCache), so the new one loads.
        PageCache.emptyIfUpdated { [weak self] in
            guard let self, self.server == server, !self.statusShown else { return }
            self.web.load(URLRequest(url: server))
        }
    }

    func reload() { onReload?() }

    /// Runs one of the app's commands in the page (as its key or button would). Nothing happens if no page is shown.
    func send(_ command: Command) { dispatch(command.rawValue) }

    /// Opens a place in the page that Settings points to (the setup checklist, the word corrections).
    func open(_ place: PagePlace) {
        show()
        dispatch(place.rawValue)
    }

    /// Asks the page to do something Settings offers without showing the window (auto-sync on or off).
    func tell(_ place: PagePlace) { dispatch(place.rawValue) }

    private func dispatch(_ detail: String) {
        guard server != nil, !statusShown else { return }
        web.evaluateJavaScript("window.dispatchEvent(new CustomEvent('ollo:command', { detail: '\(detail)' }))")
    }

    /// A button on the page asked the app for something (open a Settings tab, a place on the Mac): one of
    /// PageAction's few cases, nothing else.
    var onPageAction: ((PageAction) -> Void)?
    /// The page's view of the vault's sync, sent as it refreshes (for Settings → Notes & Sync).
    var onVault: ((VaultInfo) -> Void)?
    /// A button on one of the app's own status pages (Try Again, Open Settings…).
    var onStatusAction: ((String) -> Void)?
    /// The page has asked the server for a sync (Sync now): the sync job can run now and find the request.
    var onSyncRequested: (() -> Void)?
    /// Whether the server's page is shown, rather than one of the app's status pages: the app's commands (Sync now,
    /// auto-sync) reach the page only then.
    var onPageShown: ((Bool) -> Void)?

    func userContentController(_ c: WKUserContentController, didReceive message: WKScriptMessage) {
        guard let body = message.body as? [String: Any], message.frameInfo.isMainFrame else { return }
        if statusShown {
            // Only the app's own status page is loaded: its buttons.
            if let id = body["statusAction"] as? String { onStatusAction?(id) }
            return
        }
        guard isServer(message.frameInfo.request.url), let message = PageMessage(body) else { return }
        switch message {
        case .vault(let info): onVault?(info)
        case .systemAudio(let start): start ? startSystemAudio() : stopSystemAudio()
        case .action(let action): onPageAction?(action)
        case .syncRequested: onSyncRequested?()
        case .recording(let recording, let muted): onRecording?(recording, muted)
        case .calendarNow: onCalendarNow?()
        case .calendarNext: onCalendarNext?()
        case .share(let share): showShare(share)
        case .print(let title): printPage(title: title)
        case .reminders(let request): onReminders?(request)
        }
    }

    // MARK: The call's side without BlackHole

    private var systemAudio: SystemAudio?

    /// The page records "Everything this Mac plays": the tap's pieces go to the page as base64 16-bit samples, which
    /// puts them on the recording's right channel (web/src/recorder/capture.ts). A failure is passed on so the page
    /// can say so.
    private func startSystemAudio() {
        stopSystemAudio()
        guard RecordingNotice.allow(ask: RecordingNotice.show) else {
            web.evaluateJavaScript("window.olloSystemAudioFailed && window.olloSystemAudioFailed(\"Recording was cancelled.\")")
            return
        }
        let audio = SystemAudio { [weak self] data, rate in
            let text = data.base64EncodedString()
            DispatchQueue.main.async {
                self?.web.evaluateJavaScript("window.olloSystemAudio && window.olloSystemAudio('\(text)', \(rate))")
            }
        }
        do {
            try audio.start()
            systemAudio = audio
        } catch {
            let why = String(data: try! JSONEncoder().encode(error.localizedDescription), encoding: .utf8)!
            web.evaluateJavaScript("window.olloSystemAudioFailed && window.olloSystemAudioFailed(\(why))")
        }
    }

    private func stopSystemAudio() {
        systemAudio?.stop()
        systemAudio = nil
    }

    /// What Record records, from Settings → Recording, for the page (web/src/recorder/capture.ts, appChoice): the
    /// microphone's name (the default input's when none is chosen) and the call side ("system", "none" or a name).
    static var recordingChoice: String {
        let mic = Config.recordMic ?? AudioDevices.defaultInput?.name ?? ""
        let call = Config.recordCall ?? (SystemAudio.available ? "system" : AudioDevices.blackHole?.name ?? "none")
        return String(data: try! JSONEncoder().encode(["mic": mic, "call": call]), encoding: .utf8)!
    }

    /// Gives the page the choices changed in Settings (it reads them when Record is pressed).
    func sendRecordingChoice() {
        guard server != nil, !statusShown else { return }
        web.evaluateJavaScript("window.olloRecording = \(Self.recordingChoice)")
    }

    /// Checks a key the app read (Keys) before it is handed to anything.
    static func checkKey(_ key: String, name: String) throws -> String {
        guard Keys.looksRight(key) else {
            throw Keys.Failure(message: "The \(name) \(Keys.from) doesn't look right: it should be 40 letters and digits.")
        }
        return key
    }

    /// Runs before the page's own scripts. The page (web/src/key.ts) takes the key from window.olloApp instead of
    /// asking for it, and never stores it. As a second guard, whatever the page's version, the key is never written
    /// to this window's storage: in the app, it is kept only where Settings says (Keys), or in memory.
    static func handOver(_ key: String) -> String {
        let literal = String(data: try! JSONEncoder().encode(key), encoding: .utf8)!
        return """
        (() => {
          Object.defineProperty(window, "olloApp", { value: Object.freeze({ userKey: \(literal), systemAudio: \(SystemAudio.available) }) });
          window.olloRecording = \(recordingChoice);
          try { window.localStorage.removeItem("ollo.userKey"); } catch {}
          const setItem = Storage.prototype.setItem;
          Storage.prototype.setItem = function (name, value) {
            if (name === "ollo.userKey") return;
            return setItem.call(this, name, value);
          };
        })();
        """
    }

    /// A button on a status page: its id comes back through onStatusAction.
    /// `later`: shown only once the page has said the same thing for a while (Show the Log, Settings… while starting).
    struct StatusButton {
        let id: String
        let title: String
        var primary = false
        var later = false
    }

    /// One step of starting up, in the list under the title: done, happening now (with a note: "unlock your
    /// password manager"), or still to come.
    struct StatusStep: Encodable {
        enum State: String, Encodable { case done, now, todo }
        let title: String
        let state: State
        var note = ""
    }

    /// The steps of starting up, with the one at `at` happening now (and its note) and those before it done.
    static func steps(_ titles: [String], at: Int, note: String = "") -> [StatusStep] {
        titles.enumerated().map { i, t in
            StatusStep(title: t, state: i < at ? .done : i == at ? .now : .todo, note: i == at ? note : "")
        }
    }

    /// A page of the app's own: what it is doing (its steps, or the logo filling up when `progress` is set), or what
    /// went wrong, with buttons for what to do about it.
    func showStatus(_ title: String, detail: String = "", progress: Double? = nil, problem: Bool = false,
                    steps: [StatusStep] = [], buttons: [StatusButton] = [], log: String? = nil) {
        server = nil
        onPageShown?(false)
        stopSystemAudio()
        func json<T: Encodable>(_ v: T) -> String { String(data: try! JSONEncoder().encode(v), encoding: .utf8)! }
        let buttonList = buttons.map { ["id": $0.id, "title": $0.title, "primary": $0.primary ? "1" : "", "later": $0.later ? "1" : ""] }
        let call = "update(\(json(title)), \(json(detail)), \(progress.map { String($0) } ?? "null"), \(problem), \(json(buttonList)), \(json(log ?? "")), \(json(steps)))"
        statusCall = call
        if statusShown {
            web.evaluateJavaScript(call)
            return
        }
        statusShown = true
        let html = """
        <!doctype html><meta charset="utf-8"><style>
        :root { color-scheme: light dark; --accent: #2347c8; --on-accent: #fff; } @media (prefers-color-scheme: dark) { :root { --accent: #8fa8ff; --on-accent: #0b1a4a; } }
        body { font: 14px -apple-system; margin: 0; display: grid; place-items: center; height: 100vh; }
        main { width: min(560px, 90vw); padding: 24px; text-align: center; } h1 { font-size: 18px; font-weight: 600; }
        details, pre { text-align: left; }
        #d { white-space: pre-wrap; line-height: 1.5; }
        #logo { width: 96px; height: 96px; display: block; margin: 0 auto 6px; }
        #logo .faint { opacity: .28; }
        #logo .eq { transform-box: fill-box; transform-origin: center; animation: eq 1.1s ease-in-out infinite; }
        #logo .write { transform-box: fill-box; transform-origin: left center; animation: write 2.4s ease-in-out infinite; }
        #logo.still .eq, #logo.still .write { animation: none; }
        @keyframes eq { 0%, 100% { transform: scaleY(.42); } 50% { transform: scaleY(1); } }
        @keyframes write { 0% { transform: scaleX(.32); } 45%, 70% { transform: scaleX(1); } 100% { transform: scaleX(.32); } }
        @media (prefers-reduced-motion: reduce) { #logo .eq, #logo .write { animation: none; } }
        #s { list-style: none; padding: 0; margin: 16px auto 0; display: inline-flex; flex-direction: column; gap: 7px; text-align: left; }
        #s li { display: grid; grid-template-columns: 20px auto; column-gap: 6px; align-items: baseline; }
        #s .i { text-align: center; font-size: 12px; } #s .todo { opacity: .45; } #s .done .i { color: var(--accent); }
        #s .now { font-weight: 600; } #s .now .i { color: var(--accent); animation: dot 1.2s ease-in-out infinite; }
        #s .n { grid-column: 2; font-weight: 400; font-size: 12.5px; opacity: .7; }
        @keyframes dot { 50% { opacity: .3; } } @media (prefers-reduced-motion: reduce) { #s .now .i { animation: none; } }
        #slow { font-size: 12.5px; opacity: .65; margin-top: 18px; }
        #pct { font-size: 13px; opacity: .6; font-variant-numeric: tabular-nums; margin-top: 8px; }
        #b { display: flex; gap: 8px; flex-wrap: wrap; justify-content: center; margin-top: 18px; }
        button { font: inherit; padding: 6px 14px; border-radius: 7px; border: 1px solid #8884; background: transparent; color: inherit; cursor: pointer; }
        button.primary { background: var(--accent); border-color: var(--accent); color: var(--on-accent); font-weight: 600; }
        details { margin-top: 18px; opacity: .8; } summary { cursor: pointer; font-size: 12px; }
        pre { white-space: pre-wrap; font: 11px ui-monospace, monospace; max-height: 35vh; overflow: auto; }
        </style><main id="m"><svg id="logo" viewBox="0 0 100 100" aria-hidden="true">
        <rect width="100" height="100" rx="22" fill="#2347c8"/><g transform="translate(14 14) scale(0.72)" fill="#fff">
        <rect class="eq" style="animation-delay:-.5s" x="6" y="33" width="11" height="34" rx="5.5"/>
        <rect class="eq" style="animation-delay:-.2s" x="23" y="18" width="11" height="64" rx="5.5"/>
        <rect class="eq" style="animation-delay:-.8s" x="40" y="27" width="11" height="46" rx="5.5"/>
        <rect class="faint" x="60" y="34" width="34" height="11" rx="5.5"/><rect class="faint" x="60" y="55" width="24" height="11" rx="5.5"/>
        <rect id="n1" class="write" x="60" y="34" width="34" height="11" rx="5.5"/>
        <rect id="n2" class="write" style="animation-delay:.3s" x="60" y="55" width="24" height="11" rx="5.5"/>
        </g></svg><h1 id="t"></h1><div id="d"></div><div id="pct"></div><ol id="s"></ol><div id="slow" hidden>Taking longer than usual?</div><div id="b"></div>
        <details id="l"><summary>Details for troubleshooting</summary><pre id="lt"></pre></details></main>
        <script>
        // Ollo's mark, moving (the page's Working.tsx draws the same): the sound bars bounce while the note lines
        // write and erase. With a number, the note lines fill up instead (the first, then the second); on a problem
        // it stands still.
        function showProgress(progress, problem) {
          const logo = document.getElementById("logo"), n1 = document.getElementById("n1"), n2 = document.getElementById("n2");
          logo.setAttribute("class", problem ? "still" : "");
          const counting = progress !== null && !problem;
          for (const n of [n1, n2]) n.setAttribute("class", counting ? "" : "write");
          const p = counting ? Math.max(0, Math.min(1, progress)) : 1;
          n1.setAttribute("width", 34 * Math.min(1, p * 2));
          n2.setAttribute("width", 24 * Math.max(0, Math.min(1, p * 2 - 1)));
          document.getElementById("pct").textContent = counting ? Math.round(p * 100) + "%" : "";
        }

        let shownTitle = null, since = 0, laterTimer = 0;
        function update(title, detail, progress, problem, buttons, log, steps) {
          // Buttons marked `later` wait until the page has said the same thing for 12 seconds.
          if (title !== shownTitle) { shownTitle = title; since = Date.now(); }
          clearTimeout(laterTimer);
          document.getElementById("t").textContent = title;
          const d = document.getElementById("d");
          d.textContent = detail;
          // A sentence or two is centered under the title; steps or a list read better from the left.
          d.style.textAlign = detail.includes("\\n") ? "left" : "center";
          showProgress(progress, problem);
          const list = document.getElementById("s");
          list.style.display = steps.length ? "" : "none";
          list.replaceChildren(...steps.map((x) => {
            const li = document.createElement("li");
            li.className = x.state;
            const i = document.createElement("span");
            i.className = "i";
            i.textContent = x.state === "done" ? "✓" : x.state === "now" ? "●" : "○";
            const t = document.createElement("span");
            t.textContent = x.title;
            li.append(i, t);
            if (x.note) {
              const n = document.createElement("span");
              n.className = "n";
              n.textContent = x.note;
              li.append(n);
            }
            return li;
          }));
          const b = document.getElementById("b");
          const slow = document.getElementById("slow");
          const later = [];
          b.replaceChildren(...buttons.map((x) => {
            const e = document.createElement("button");
            e.textContent = x.title;
            if (x.primary) e.className = "primary";
            e.onclick = () => window.webkit.messageHandlers.ollo.postMessage({ statusAction: x.id });
            if (x.later) { e.hidden = true; later.push(e); }
            return e;
          }));
          slow.hidden = true;
          if (later.length) {
            laterTimer = setTimeout(() => { later.forEach((e) => (e.hidden = false)); slow.hidden = false; },
                                    Math.max(0, 12000 - (Date.now() - since)));
          }
          document.getElementById("l").style.display = log ? "block" : "none";
          document.getElementById("lt").textContent = log;
        }
        \(call);
        </script>
        """
        web.loadHTMLString(html, baseURL: nil)
    }

    // MARK: The calendar, sharing, printing and Reminders, for the page (web/src/calendar, appBridge.ts)

    /// The page asked for the calendar event happening now: the app answers with sendCalendarNow.
    var onCalendarNow: (() -> Void)?
    /// The page asked for the next calendar event (its Home): the app answers with sendCalendarNext.
    var onCalendarNext: (() -> Void)?
    /// The page asked to add items to Reminders: the app answers with sendRemindersDone.
    var onReminders: ((RemindersRequest) -> Void)?
    private var shareTitle = ""

    /// The event (CalendarChoice.json: an object, or null) for the page, if it is shown.
    func sendCalendarNow(_ json: String) {
        guard server != nil, !statusShown else { return }
        web.evaluateJavaScript("window.olloCalendarNow && window.olloCalendarNow(\(json))")
    }

    /// The next event (CalendarChoice.json: an object, or null) for the page, if it is shown.
    func sendCalendarNext(_ json: String) {
        guard server != nil, !statusShown else { return }
        web.evaluateJavaScript("window.olloCalendarNext && window.olloCalendarNext(\(json))")
    }

    /// How adding to Reminders went: `{ added: n }` or `{ error: "…" }`.
    func sendRemindersDone(added: Int?, error: String?) {
        guard server != nil, !statusShown else { return }
        let body: String
        if let added {
            body = "{\"added\":\(added)}"
        } else {
            body = "{\"error\":" + String(data: try! JSONEncoder().encode(error ?? "Reminders didn't answer."), encoding: .utf8)! + "}"
        }
        web.evaluateJavaScript("window.olloRemindersDone && window.olloRemindersDone(\(body))")
    }

    /// The share menu (Mail, Messages, Notes, AirDrop…) at the top of the window, with the page's text and link.
    private func showShare(_ share: ShareRequest) {
        show()
        shareTitle = share.title
        var items: [Any] = [share.text]
        if let url = share.url { items.append(url) }
        let picker = NSSharingServicePicker(items: items)
        picker.delegate = self
        let b = web.bounds
        let top = web.isFlipped ? b.minY + 8 : b.maxY - 8
        picker.show(relativeTo: NSRect(x: b.midX - 1, y: top, width: 2, height: 1), of: web,
                    preferredEdge: web.isFlipped ? .maxY : .minY)
    }

    func sharingServicePicker(_ picker: NSSharingServicePicker, didChoose service: NSSharingService?) {
        // Mail takes it as the subject.
        service?.subject = shareTitle
    }

    /// Prints what the page shows, with its print stylesheet; the print panel's PDF menu saves it instead.
    private func printPage(title: String) {
        show()
        let info = NSPrintInfo.shared.copy() as! NSPrintInfo
        info.horizontalPagination = .fit
        info.verticalPagination = .automatic
        info.isHorizontallyCentered = false
        info.isVerticallyCentered = false
        let op = web.printOperation(with: info)
        op.jobTitle = title.isEmpty ? "Ollo" : title
        op.showsPrintPanel = true
        op.showsProgressPanel = true
        // Without a size the web view prints blank pages.
        op.view?.frame = web.bounds
        op.runModal(for: window, delegate: nil, didRun: nil, contextInfo: nil)
    }

    // MARK: Staying on the server; everything else opens in the browser

    private func isServer(_ url: URL?) -> Bool { Self.onServer(url, server) }

    /// Whether `url` is on `server` (its scheme, host and port): the only place the window goes.
    nonisolated static func onServer(_ url: URL?, _ server: URL?) -> Bool {
        guard let server, let url, let scheme = url.scheme?.lowercased() else { return false }
        return scheme == server.scheme && url.host?.lowercased() == server.host?.lowercased() && url.port == server.port
    }

    func webView(_ webView: WKWebView, decidePolicyFor action: WKNavigationAction,
                 decisionHandler: @escaping @MainActor (WKNavigationActionPolicy) -> Void) {
        if action.shouldPerformDownload { return decisionHandler(.download) }
        let url = action.request.url
        let scheme = url?.scheme?.lowercased() ?? ""
        if isServer(url) || ["about", "blob", "data"].contains(scheme) { return decisionHandler(.allow) }
        if action.targetFrame?.isMainFrame ?? true, let url, ExternalLink.opens(url) {
            NSWorkspace.shared.open(url)
        }
        decisionHandler(.cancel)
    }

    func webView(_ webView: WKWebView, decidePolicyFor response: WKNavigationResponse,
                 decisionHandler: @escaping @MainActor (WKNavigationResponsePolicy) -> Void) {
        decisionHandler(response.canShowMIMEType ? .allow : .download)
    }

    /// target="_blank" links (the Trax console, links in notes) open in the default browser, and the allowlist's
    /// other links (mailto:, things:, omnifocus:, todoist:) in their apps (ExternalLink).
    func webView(_ webView: WKWebView, createWebViewWith configuration: WKWebViewConfiguration,
                 for action: WKNavigationAction, windowFeatures: WKWindowFeatures) -> WKWebView? {
        if let url = action.request.url, ExternalLink.opens(url) {
            NSWorkspace.shared.open(url)
        }
        return nil
    }

    func webView(_ webView: WKWebView, didFailProvisionalNavigation navigation: WKNavigation!, withError error: Error) {
        let code = (error as NSError).code
        guard code != NSURLErrorCancelled, code != 102 /* frame load interrupted: a download */ else { return }
        let host = server?.host ?? "the server"
        showStatus("Ollo can't reach \(host).",
                   detail: Config.mode == .remote
                       ? "Check that Tailscale is on and connected (its menu bar icon), and that the server is running. Then try again."
                       : "Ollo's server on this Mac isn't answering. Try again; if it keeps happening, restart Ollo.",
                   problem: true,
                   buttons: [StatusButton(id: "retry", title: "Try Again", primary: true), StatusButton(id: "settings", title: "Settings…")],
                   log: error.localizedDescription)
    }

    func webView(_ webView: WKWebView, didStartProvisionalNavigation navigation: WKNavigation!) {
        // A new page (a reload) isn't recording yet.
        stopSystemAudio()
    }

    func webView(_ webView: WKWebView, didFinish navigation: WKNavigation!) {
        if statusShown { webView.evaluateJavaScript(statusCall) }
    }

    func webViewWebContentProcessDidTerminate(_ webView: WKWebView) { if server != nil { reload() } }

    // MARK: The microphone, for the server's page only

    func webView(_ webView: WKWebView, requestMediaCapturePermissionFor origin: WKSecurityOrigin,
                 initiatedByFrame frame: WKFrameInfo, type: WKMediaCaptureType,
                 decisionHandler: @escaping @MainActor (WKPermissionDecision) -> Void) {
        guard let server else { return decisionHandler(.deny) }
        let ours = origin.protocol == server.scheme && origin.host.lowercased() == server.host?.lowercased()
            && (origin.port == (server.port ?? 0) || (origin.port == 0 && server.port == nil))
        guard ours && type == .microphone else { return decisionHandler(.deny) }
        // The first recording: what recording a call means, once (RecordingNotice). Shown after WebKit's call returns.
        DispatchQueue.main.async {
            decisionHandler(RecordingNotice.allow(ask: RecordingNotice.show) ? .grant : .deny)
        }
    }

    // MARK: confirm(), alert() and file pickers, as a browser has them

    // The async forms: their completion-handler twins are typed differently by each macOS SDK (@MainActor in newer
    // ones, @Sendable in older), and a near miss isn't an error, just a method WebKit never calls, so confirm() would
    // answer No by itself. These are spelled the same in every SDK. MainWindowDelegateTests checks WebKit sees them.
    func webView(_ webView: WKWebView, runJavaScriptAlertPanelWithMessage message: String,
                 initiatedByFrame frame: WKFrameInfo) async {
        let alert = NSAlert()
        alert.messageText = message
        _ = await alert.beginSheetModal(for: window)
    }

    func webView(_ webView: WKWebView, runJavaScriptConfirmPanelWithMessage message: String,
                 initiatedByFrame frame: WKFrameInfo) async -> Bool {
        let alert = NSAlert()
        alert.messageText = message
        alert.addButton(withTitle: "OK")
        alert.addButton(withTitle: "Cancel")
        return await alert.beginSheetModal(for: window) == .alertFirstButtonReturn
    }

    func webView(_ webView: WKWebView, runOpenPanelWith parameters: WKOpenPanelParameters,
                 initiatedByFrame frame: WKFrameInfo, completionHandler: @escaping @MainActor ([URL]?) -> Void) {
        let panel = NSOpenPanel()
        panel.allowsMultipleSelection = parameters.allowsMultipleSelection
        panel.canChooseDirectories = parameters.allowsDirectories
        panel.canChooseFiles = true
        panel.beginSheetModal(for: window) { completionHandler($0 == .OK ? panel.urls : nil) }
    }

    // MARK: Downloads (a recording saved from the recorder) go to ~/Downloads

    func webView(_ webView: WKWebView, navigationAction: WKNavigationAction, didBecome download: WKDownload) {
        download.delegate = self
    }

    func webView(_ webView: WKWebView, navigationResponse: WKNavigationResponse, didBecome download: WKDownload) {
        download.delegate = self
    }

    func download(_ download: WKDownload, decideDestinationUsing response: URLResponse, suggestedFilename: String,
                  completionHandler: @escaping @MainActor (URL?) -> Void) {
        let folder = FileManager.default.urls(for: .downloadsDirectory, in: .userDomainMask)[0]
        let name = (suggestedFilename as NSString).lastPathComponent
        let base = (name as NSString).deletingPathExtension
        let ext = (name as NSString).pathExtension
        var target = folder.appendingPathComponent(name)
        var n = 2
        while FileManager.default.fileExists(atPath: target.path) {
            target = folder.appendingPathComponent(ext.isEmpty ? "\(base) \(n)" : "\(base) \(n).\(ext)")
            n += 1
        }
        completionHandler(target)
    }

    func downloadDidFinish(_ download: WKDownload) {
        if let url = download.progress.fileURL { NSWorkspace.shared.activateFileViewerSelecting([url]) }
    }
}

/// The page's messages, without the content controller keeping the window alive.
final class WeakHandler: NSObject, WKScriptMessageHandler {
    weak var target: (any WKScriptMessageHandler)?
    init(_ target: any WKScriptMessageHandler) { self.target = target }
    func userContentController(_ c: WKUserContentController, didReceive message: WKScriptMessage) {
        target?.userContentController(c, didReceive: message)
    }
}

/// What the page tells the app (web/src/key.ts, recorder/capture.ts, calendar/ and appBridge.ts post these).
/// Anything else is ignored.
enum PageMessage: Equatable {
    /// How the vault's sync is going, for Settings → Notes & Sync.
    case vault(VaultInfo)
    /// Record what this Mac plays (start), or stop.
    case systemAudio(start: Bool)
    /// One of the page's buttons that the app answers (a Settings tab, a place on the Mac).
    case action(PageAction)
    /// The server has the page's sync request (`requestSync` answered without a problem).
    case syncRequested
    /// Whether the page is recording, and muted, for the menu bar item.
    case recording(Bool, muted: Bool)
    /// The calendar event happening now, for the page (answered with window.olloCalendarNow).
    case calendarNow
    /// The next calendar event, for the page's Home (answered with window.olloCalendarNext).
    case calendarNext
    /// The share menu, with this text (web/src/appBridge.ts).
    case share(ShareRequest)
    /// Print the page (Save as PDF is in the print panel).
    case print(title: String)
    /// Add these to Apple Reminders (answered with window.olloRemindersDone).
    case reminders(RemindersRequest)

    init?(_ body: [String: Any]) {
        // The bridge's messages are checked strictly: one key, and a body of the right shape (PageBridge.swift).
        if body.keys.contains(where: { ["calendarNow", "calendarNext", "share", "print", "reminders"].contains($0) }) {
            guard body.count == 1 else { return nil }
            if let ask = body["calendarNow"] {
                guard Bridge.isTrue(ask) else { return nil }
                self = .calendarNow
            } else if let ask = body["calendarNext"] {
                guard Bridge.isTrue(ask) else { return nil }
                self = .calendarNext
            } else if let share = ShareRequest(body["share"]) {
                self = .share(share)
            } else if let p = body["print"] as? [String: Any], Bridge.only(p, ["title"]),
                      let title = Bridge.text(p["title"], max: Bridge.maxTitle) {
                self = .print(title: title)
            } else if let reminders = RemindersRequest(body["reminders"]) {
                self = .reminders(reminders)
            } else {
                return nil
            }
            return
        }
        if let vault = body["vault"] as? [String: Any] {
            // The page's dates are JavaScript's toISOString, with milliseconds.
            let at = (vault["syncedAt"] as? String).flatMap {
                (try? Date($0, strategy: Date.ISO8601FormatStyle(includingFractionalSeconds: true))) ?? (try? Date($0, strategy: .iso8601))
            }
            self = .vault(VaultInfo(state: vault["state"] as? String ?? "Unknown", autoSync: vault["autoSync"] as? Bool ?? false, syncedAt: at))
        } else if let want = body["systemAudio"] as? String {
            self = .systemAudio(start: want == "start")
        } else if let name = body["action"] as? String {
            guard let action = PageAction(rawValue: name) else { return nil }
            self = .action(action)
        } else if body["syncRequested"] as? Bool == true {
            self = .syncRequested
        } else if let recording = body["recording"] as? Bool {
            self = .recording(recording, muted: body["muted"] as? Bool ?? false)
        } else {
            return nil
        }
    }
}

/// What the page may ask the app to do (web/src/key.ts, AppAction).
enum PageAction: String {
    case settingsGeneral = "settings.general"
    case settingsModels = "settings.models"
    case settingsStorage = "settings.storage"
    case privacyMicrophone = "privacy.microphone"
    case audioMidi = "audio.midi"
    case notesReveal = "notes.reveal"
    case notesObsidian = "notes.obsidian"
    case privacyAudio = "privacy.audio"
    case audioAllow = "audio.allow"
    case settingsRecording = "settings.recording"
    case reload
    case settingsNotes = "settings.notes"
    case settingsCalendar = "settings.calendar"
    case settingsShortcuts = "settings.shortcuts"
}

/// Places in the page the app's Settings and Help menu open (the page's own `ollo:command` names).
enum PagePlace: String {
    case setup, corrections
    case autosyncOn = "autosync-on", autosyncOff = "autosync-off"
}
