import AppKit
import WebKit

/// The live panel's page: the server's own page at `/?view=live-panel` (the same origin as the window's), which
/// follows the live session by itself (`GET /live/current`), so it needs nothing per recording.
enum LivePanelPage {
    static let view = "live-panel"

    /// `<server>/?view=live-panel`.
    static func url(server: URL) -> URL {
        var parts = URLComponents(url: server, resolvingAgainstBaseURL: false)!
        parts.path = "/"
        parts.queryItems = [URLQueryItem(name: "view", value: view)]
        parts.fragment = nil
        return parts.url!
    }

    /// Whether a navigation in the panel's main frame stays on its page: on the server, with `view=live-panel`.
    /// Anywhere else on the server (a meeting's page, say) is the window's business, not a 360-point panel's.
    static func isPanelPage(_ url: URL?, server: URL?) -> Bool {
        guard MainWindow.onServer(url, server), let url,
              let items = URLComponents(url: url, resolvingAgainstBaseURL: false)?.queryItems else { return false }
        return items.contains { $0.name == "view" && $0.value == view }
    }
}

/// Where the panel goes and how big it may be. The frame is kept in defaults (`LivePanelFrame`, "x y width height")
/// and brought back inside a screen each time the panel shows: a screen unplugged since doesn't lose it.
enum LivePanelFrame {
    static let defaultSize = NSSize(width: 360, height: 560)
    static let minSize = NSSize(width: 280, height: 320)
    static let maxSize = NSSize(width: 720, height: 1400)
    /// Away from the screen's edges when placed for the first time (its top right corner).
    static let inset: CGFloat = 20
    static let key = "LivePanelFrame"

    static func encode(_ frame: NSRect) -> String {
        [frame.minX, frame.minY, frame.width, frame.height].map { String(Double($0)) }.joined(separator: " ")
    }

    static func decode(_ text: String?) -> NSRect? {
        guard let parts = text?.split(separator: " ").compactMap({ Double($0) }), parts.count == 4,
              parts.allSatisfy(\.isFinite), parts[2] > 0, parts[3] > 0 else { return nil }
        return NSRect(x: parts[0], y: parts[1], width: parts[2], height: parts[3])
    }

    /// The first time: the default size, in the top right corner of the first screen (the one with the menu bar).
    static func placed(screens: [NSRect]) -> NSRect {
        guard let screen = screens.first else { return NSRect(origin: .zero, size: defaultSize) }
        let size = NSSize(width: min(defaultSize.width, screen.width), height: min(defaultSize.height, screen.height))
        return NSRect(x: max(screen.minX, screen.maxX - size.width - inset), y: max(screen.minY, screen.maxY - size.height - inset),
                      width: size.width, height: size.height)
    }

    /// `frame` within the size bounds, moved wholly inside the screen it overlaps most (or the first, if none).
    static func clamp(_ frame: NSRect, screens: [NSRect]) -> NSRect {
        var w = min(max(frame.width, minSize.width), maxSize.width)
        var h = min(max(frame.height, minSize.height), maxSize.height)
        guard let first = screens.first else { return NSRect(x: frame.minX, y: frame.minY, width: w, height: h) }
        func overlap(_ s: NSRect) -> CGFloat {
            let i = s.intersection(frame)
            return i.isNull ? 0 : i.width * i.height
        }
        let best = screens.max { overlap($0) < overlap($1) }!
        let screen = overlap(best) > 0 ? best : first
        w = min(w, screen.width)
        h = min(h, screen.height)
        let x = min(max(frame.minX, screen.minX), screen.maxX - w)
        let y = min(max(frame.minY, screen.minY), screen.maxY - h)
        return NSRect(x: x, y: y, width: w, height: h)
    }

    /// Where the panel shows: where it was left (`saved`), kept on a screen, or placed afresh.
    static func restore(_ saved: String?, screens: [NSRect]) -> NSRect {
        decode(saved).map { clamp($0, screens: screens) } ?? placed(screens: screens)
    }
}

/// When the panel shows and hides by itself: it opens when a recording starts and closes a minute after it stops,
/// with Settings → Recording's "Show the live panel while recording" on (`LivePanelWhileRecording`, on by default).
/// Shown or hidden by hand (the menus, its shortcut, its close button), it stays so until the next start or stop.
enum LivePanelRule {
    enum Step: Equatable { case nothing, show, hideLater }

    static let key = "LivePanelWhileRecording"
    static let hideAfter: Duration = .seconds(60)

    static func whileRecording(_ defaults: UserDefaults = .standard) -> Bool {
        defaults.object(forKey: key) == nil ? true : defaults.bool(forKey: key)
    }

    static func setWhileRecording(_ on: Bool, _ defaults: UserDefaults = .standard) {
        defaults.set(on, forKey: key)
    }

    /// What a change of the recording state does (the page reports it again on every mute: no change, nothing).
    static func step(wasRecording: Bool, recording: Bool, whileRecording: Bool) -> Step {
        guard whileRecording, wasRecording != recording else { return .nothing }
        return recording ? .show : .hideLater
    }

    /// The minute is up: it closes only if nothing has started again (and the setting is still on).
    static func hideNow(recording: Bool, whileRecording: Bool) -> Bool { !recording && whileRecording }
}

/// The live panel: the server's live page in a small floating panel, above the call app (a full-screen one too), on
/// every Space. It doesn't take the keyboard from the call app when clicked, unless a text field in it is focused. Its
/// page is signed in as the window's is (MainWindow.handOver: the key in memory, never in a URL or a file), and held
/// to the same rules: it stays on the server, links go through ExternalLink, and messages come only from the
/// server's page in its main frame, through PageMessage.
@MainActor
final class LivePanel: NSObject, NSWindowDelegate, WKNavigationDelegate, WKUIDelegate, WKScriptMessageHandler {
    private(set) var panel: NSPanel!
    private var web: PanelWebView!
    private let defaults: UserDefaults
    /// The server whose page the panel may show, once the window's page is shown (signIn); nil otherwise.
    private var server: URL?
    /// The panel's page has been asked for since the last sign-in, and has loaded.
    private var requested = false
    private var ready = false
    private var recording = false
    private var hideTask: Task<Void, Never>?

    /// A button on the panel's page asked for a Settings tab or a place on the Mac.
    var onPageAction: ((PageAction) -> Void)?
    /// The page asked the server for a sync.
    var onSyncRequested: (() -> Void)?
    /// The page tried to go elsewhere on the server (a meeting's page): the window comes up instead.
    var onOpenWindow: (() -> Void)?
    /// The calendar event happening now (MeetingCalendar.nowJSON: an object, or null).
    var calendarNow: (() -> String)?

    /// The page's own world can't post this: a separate content world sees only the DOM, and says when a text
    /// field in the page took the focus, so the panel then takes the keyboard.
    private static let focusWorld = WKContentWorld.world(name: "OlloLivePanel")
    private static let focusScript = """
    document.addEventListener("focusin", (e) => {
      const t = e.target;
      if (!t) return;
      const kind = t.tagName === "INPUT" ? (t.type || "text").toLowerCase() : "";
      const typing = t.isContentEditable || t.tagName === "TEXTAREA" || t.tagName === "SELECT" ||
        (t.tagName === "INPUT" && !["button", "checkbox", "radio", "submit", "reset", "range", "color", "file", "image", "hidden"].includes(kind));
      if (typing) window.webkit.messageHandlers.olloPanelFocus.postMessage(true);
    }, true);
    """

    init(defaults: UserDefaults = .standard) {
        self.defaults = defaults
        super.init()
        let config = WKWebViewConfiguration()
        // The window's store (the default one): the same origin, the same storage.
        config.websiteDataStore = .default()
        config.userContentController.add(WeakHandler(self), name: "ollo")
        config.userContentController.add(WeakHandler(self), contentWorld: Self.focusWorld, name: "olloPanelFocus")
        web = PanelWebView(frame: .zero, configuration: config)
        web.navigationDelegate = self
        web.uiDelegate = self
        web.allowsBackForwardNavigationGestures = false
        web.setValue(false, forKey: "drawsBackground")
        resetScripts(key: nil)

        let frame = LivePanelFrame.restore(defaults.string(forKey: LivePanelFrame.key), screens: Self.screens)
        panel = KeyablePanel(contentRect: frame,
                             styleMask: [.titled, .closable, .resizable, .utilityWindow, .nonactivatingPanel],
                             backing: .buffered, defer: true)
        panel.setFrame(frame, display: false)
        panel.title = "\(Flavor.name) Live"
        panel.level = .floating
        panel.isFloatingPanel = true
        // Above a full-screen call, on every Space; out of ⌘` and the Window menu, like a utility panel.
        panel.collectionBehavior = [.canJoinAllSpaces, .fullScreenAuxiliary, .ignoresCycle]
        panel.hidesOnDeactivate = false
        panel.becomesKeyOnlyIfNeeded = true
        panel.isExcludedFromWindowsMenu = true
        panel.isReleasedWhenClosed = false
        panel.minSize = LivePanelFrame.minSize
        panel.maxSize = LivePanelFrame.maxSize
        panel.tabbingMode = .disallowed
        panel.contentView = web
        panel.initialFirstResponder = web
        panel.delegate = self
    }

    private static var screens: [NSRect] { NSScreen.screens.map(\.visibleFrame) }

    var isVisible: Bool { panel.isVisible }

    // MARK: Showing and hiding

    /// Shows the panel without making Ollo the active app or taking the keyboard.
    func show() {
        hideTask?.cancel()
        hideTask = nil
        panel.setFrame(LivePanelFrame.clamp(panel.frame, screens: Self.screens), display: false)
        panel.orderFrontRegardless()
        if server == nil {
            if web.url == nil { showWaiting() }
        } else if !requested {
            loadPage()
        } else if ready {
            sendCalendarIfRecording()
        }
    }

    func hide() {
        hideTask?.cancel()
        hideTask = nil
        saveFrame()
        panel.orderOut(nil)
    }

    func toggle() { isVisible ? hide() : show() }

    /// The page reports the recording (MainWindow.onRecording): the panel opens on a start and closes a minute after
    /// a stop, if Settings says so.
    func recordingChanged(_ now: Bool) {
        let was = recording
        recording = now
        if now {
            hideTask?.cancel()
            hideTask = nil
        }
        switch LivePanelRule.step(wasRecording: was, recording: now, whileRecording: LivePanelRule.whileRecording(defaults)) {
        case .nothing: break
        case .show: show()
        case .hideLater:
            hideTask?.cancel()
            hideTask = Task { [weak self] in
                try? await Task.sleep(for: LivePanelRule.hideAfter)
                guard let self, !Task.isCancelled else { return }
                if LivePanelRule.hideNow(recording: self.recording, whileRecording: LivePanelRule.whileRecording(self.defaults)) { self.hide() }
            }
        }
    }

    // MARK: Signing in, as the window does

    /// The window's page is shown with this key: the panel's page gets it the same way (in memory, before the page's
    /// own scripts). It loads now if the panel is up, else when it shows.
    func signIn(server: URL, userKey: String) {
        self.server = server
        resetScripts(key: userKey)
        requested = false
        ready = false
        if isVisible { loadPage() }
    }

    /// The window shows one of the app's status pages (the server stopped, or isn't proven ours yet): the panel's
    /// page goes too, with its key, so nothing asks the port with it meanwhile.
    func signOut() {
        guard server != nil else { return }
        server = nil
        resetScripts(key: nil)
        if requested || isVisible { showWaiting() }
        requested = false
        ready = false
    }

    private func resetScripts(key: String?) {
        let scripts = web.configuration.userContentController
        scripts.removeAllUserScripts()
        scripts.addUserScript(WKUserScript(source: Self.focusScript, injectionTime: .atDocumentStart, forMainFrameOnly: true, in: Self.focusWorld))
        if let key {
            scripts.addUserScript(WKUserScript(source: MainWindow.handOver(key), injectionTime: .atDocumentStart, forMainFrameOnly: true))
        }
    }

    private func loadPage() {
        guard let server else { return }
        requested = true
        ready = false
        web.load(URLRequest(url: LivePanelPage.url(server: server)))
    }

    /// While Ollo isn't open (starting, or its server stopped): a line of the app's own, no key anywhere.
    private func showWaiting(_ text: String = "The live panel shows once Ollo is open.") {
        let literal = String(data: try! JSONEncoder().encode(text), encoding: .utf8)!
        web.loadHTMLString("""
        <!doctype html><meta charset="utf-8"><style>
        :root { color-scheme: light dark; } body { font: 13px -apple-system; margin: 0; display: grid; place-items: center;
        height: 100vh; text-align: center; opacity: .7; } p { padding: 0 24px; }
        </style><p id="t"></p><script>document.getElementById("t").textContent = \(literal);</script>
        """, baseURL: nil)
    }

    /// The meeting happening now, for the page, when the panel opens during a recording (the window gets it as the
    /// recording starts: MainWindow.sendCalendarNow).
    private func sendCalendarIfRecording() {
        guard recording, let json = calendarNow?() else { return }
        sendCalendarNow(json)
    }

    private func sendCalendarNow(_ json: String) {
        guard server != nil, ready else { return }
        web.evaluateJavaScript("window.olloCalendarNow && window.olloCalendarNow(\(json))")
    }

    // MARK: The page's messages: the server's page, its main frame, PageMessage's checks

    func userContentController(_ c: WKUserContentController, didReceive message: WKScriptMessage) {
        guard message.frameInfo.isMainFrame, server != nil, MainWindow.onServer(message.frameInfo.request.url, server) else { return }
        if message.name == "olloPanelFocus" {
            // A text field took the focus: the panel takes the keyboard (Ollo stays in the background).
            if isVisible {
                panel.makeKey()
                panel.makeFirstResponder(web)
            }
            return
        }
        guard let body = message.body as? [String: Any], let message = PageMessage(body) else { return }
        switch message {
        case .calendarNow: if let json = calendarNow?() { sendCalendarNow(json) }
        case .action(.reload): if requested { loadPage() } // the panel's page, never the window's (a recording)
        case .action(let action): onPageAction?(action)
        case .syncRequested: onSyncRequested?()
        // The window's page records, reports the recording and the vault, and shares, prints and adds reminders.
        case .recording, .vault, .systemAudio, .share, .print, .reminders: break
        }
    }

    // MARK: Staying on the panel's page; links open in the browser, as the window's do

    func webView(_ webView: WKWebView, decidePolicyFor action: WKNavigationAction,
                 decisionHandler: @escaping @MainActor (WKNavigationActionPolicy) -> Void) {
        let url = action.request.url
        let scheme = url?.scheme?.lowercased() ?? ""
        let main = action.targetFrame?.isMainFrame ?? true
        if action.shouldPerformDownload { return decisionHandler(.cancel) }
        if ["about", "blob", "data"].contains(scheme) { return decisionHandler(.allow) }
        if main ? LivePanelPage.isPanelPage(url, server: server) : MainWindow.onServer(url, server) { return decisionHandler(.allow) }
        if main, MainWindow.onServer(url, server) {
            onOpenWindow?()
        } else if main, let url, ExternalLink.opens(url) {
            NSWorkspace.shared.open(url)
        }
        decisionHandler(.cancel)
    }

    func webView(_ webView: WKWebView, decidePolicyFor response: WKNavigationResponse,
                 decisionHandler: @escaping @MainActor (WKNavigationResponsePolicy) -> Void) {
        decisionHandler(response.canShowMIMEType ? .allow : .cancel)
    }

    func webView(_ webView: WKWebView, createWebViewWith configuration: WKWebViewConfiguration,
                 for action: WKNavigationAction, windowFeatures: WKWindowFeatures) -> WKWebView? {
        if let url = action.request.url, ExternalLink.opens(url) { NSWorkspace.shared.open(url) }
        return nil
    }

    func webView(_ webView: WKWebView, didFinish navigation: WKNavigation!) {
        guard server != nil, requested, MainWindow.onServer(webView.url, server) else { return }
        ready = true
        sendCalendarIfRecording()
    }

    func webView(_ webView: WKWebView, didFailProvisionalNavigation navigation: WKNavigation!, withError error: Error) {
        let code = (error as NSError).code
        guard code != NSURLErrorCancelled, code != 102, server != nil else { return }
        requested = false // tried again the next time it shows
        showWaiting("Ollo isn't answering. The live panel tries again when it next opens.")
    }

    func webViewWebContentProcessDidTerminate(_ webView: WKWebView) {
        if server != nil, requested { loadPage() }
    }

    /// The panel never records: the window's page does.
    func webView(_ webView: WKWebView, requestMediaCapturePermissionFor origin: WKSecurityOrigin,
                 initiatedByFrame frame: WKFrameInfo, type: WKMediaCaptureType,
                 decisionHandler: @escaping @MainActor (WKPermissionDecision) -> Void) {
        decisionHandler(.deny)
    }

    // The async forms, as in MainWindow (its comment says why); LivePanelTests checks WebKit sees them.
    func webView(_ webView: WKWebView, runJavaScriptAlertPanelWithMessage message: String,
                 initiatedByFrame frame: WKFrameInfo) async {
        let alert = NSAlert()
        alert.messageText = message
        _ = await alert.beginSheetModal(for: panel)
    }

    func webView(_ webView: WKWebView, runJavaScriptConfirmPanelWithMessage message: String,
                 initiatedByFrame frame: WKFrameInfo) async -> Bool {
        let alert = NSAlert()
        alert.messageText = message
        alert.addButton(withTitle: "OK")
        alert.addButton(withTitle: "Cancel")
        return await alert.beginSheetModal(for: panel) == .alertFirstButtonReturn
    }

    // MARK: The panel's frame, remembered

    func windowShouldClose(_ sender: NSWindow) -> Bool {
        hide()
        return false
    }

    func windowDidMove(_ notification: Notification) { saveFrame() }
    func windowDidEndLiveResize(_ notification: Notification) { saveFrame() }

    private func saveFrame() {
        defaults.set(LivePanelFrame.encode(panel.frame), forKey: LivePanelFrame.key)
    }
}

/// Takes the keyboard only when asked (a text field focused in the page), never just for a click.
private final class KeyablePanel: NSPanel {
    override var canBecomeKey: Bool { true }
    override var canBecomeMain: Bool { false }
}

/// A click on a button in the panel works the first time, without the panel being key first.
private final class PanelWebView: WKWebView {
    override func acceptsFirstMouse(for event: NSEvent?) -> Bool { true }
    override var needsPanelToBecomeKey: Bool { false }
}
