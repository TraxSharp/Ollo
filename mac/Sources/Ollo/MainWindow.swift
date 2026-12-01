import AppKit
import UniformTypeIdentifiers
import WebKit

/// The page, served by the Ollo server, in a window of its own. Closing the window only hides it: the page keeps
/// running (a recording in progress goes on, and the app's commands still reach it) and the app stays in the menu bar.
@MainActor
final class MainWindow: NSObject, NSWindowDelegate, WKNavigationDelegate, WKUIDelegate, WKDownloadDelegate, WKScriptMessageHandler {
    /// The server whose page is shown; nil while a status page is.
    private(set) var server: URL?
    private(set) var window: NSWindow!
    private var web: WKWebView!
    private var statusShown = false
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
        window.title = "Ollo"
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

    // MARK: Loading, with the user key from 1Password

    /// Shows the page of `server`, handing it the user key (read by the app with `op read`) in memory.
    func load(server: URL, userKey: String) {
        self.server = server
        statusShown = false
        let scripts = web.configuration.userContentController
        scripts.removeAllUserScripts()
        scripts.addUserScript(WKUserScript(source: Self.handOver(userKey), injectionTime: .atDocumentStart, forMainFrameOnly: true))
        web.load(URLRequest(url: server))
    }

    func reload() { onReload?() }

    /// Runs one of the app's commands in the page (as its key or button would). Nothing happens if no page is shown.
    func send(_ command: Command) {
        guard server != nil, !statusShown else { return }
        web.evaluateJavaScript("window.dispatchEvent(new CustomEvent('ollo:command', { detail: '\(command.rawValue)' }))")
    }

    /// A button on the page asked the app for something (open a Settings tab, a place on the Mac): one of
    /// PageAction's few cases, nothing else.
    var onPageAction: ((PageAction) -> Void)?
    /// A button on one of the app's own status pages (Try Again, Open Settings…).
    var onStatusAction: ((String) -> Void)?

    func userContentController(_ c: WKUserContentController, didReceive message: WKScriptMessage) {
        guard let body = message.body as? [String: Any], message.frameInfo.isMainFrame else { return }
        if statusShown {
            // Only the app's own status page is loaded: its buttons.
            if let id = body["statusAction"] as? String { onStatusAction?(id) }
            return
        }
        guard isServer(message.frameInfo.request.url) else { return }
        if let action = (body["action"] as? String).flatMap(PageAction.init(rawValue:)) {
            onPageAction?(action)
            return
        }
        onRecording?(body["recording"] as? Bool ?? false, body["muted"] as? Bool ?? false)
    }

    /// Checks a user key read from 1Password before it is handed to anything.
    static func checkKey(_ key: String, ref: String) throws -> String {
        guard key.count >= 32, key.allSatisfy({ $0.isASCII && ($0.isLetter || $0.isNumber) }) else {
            throw OnePassword.Failure(message: "The key in 1Password at \(ref) doesn't look right: it should be 40 letters and digits.")
        }
        return key
    }

    /// Runs before the page's own scripts. The page (web/src/key.ts) takes the key from window.olloApp instead of
    /// asking for it, and never stores it. As a second guard, whatever the page's version, the key is never written
    /// to this window's storage: in the app, 1Password is the only place it is kept.
    private static func handOver(_ key: String) -> String {
        let literal = String(data: try! JSONEncoder().encode(key), encoding: .utf8)!
        return """
        (() => {
          Object.defineProperty(window, "olloApp", { value: Object.freeze({ userKey: \(literal) }) });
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
    struct StatusButton {
        let id: String
        let title: String
        var primary = false
    }

    /// A page of the app's own: what it is doing (with a progress bar when `progress` is set), or what went wrong,
    /// with buttons for what to do about it.
    func showStatus(_ title: String, detail: String = "", progress: Double? = nil, problem: Bool = false,
                    buttons: [StatusButton] = [], log: String? = nil) {
        server = nil
        func json<T: Encodable>(_ v: T) -> String { String(data: try! JSONEncoder().encode(v), encoding: .utf8)! }
        let buttonList = buttons.map { ["id": $0.id, "title": $0.title, "primary": $0.primary ? "1" : ""] }
        let call = "update(\(json(title)), \(json(detail)), \(progress.map { String($0) } ?? "null"), \(problem), \(json(buttonList)), \(json(log ?? "")))"
        if statusShown {
            web.evaluateJavaScript(call)
            return
        }
        statusShown = true
        let html = """
        <!doctype html><meta charset="utf-8"><style>
        :root { color-scheme: light dark; --accent: #2347c8; } @media (prefers-color-scheme: dark) { :root { --accent: #8fa8ff; } }
        body { font: 14px -apple-system; margin: 0; display: grid; place-items: center; height: 100vh; }
        main { width: min(560px, 90vw); padding: 24px; } h1 { font-size: 18px; font-weight: 600; }
        #d { white-space: pre-wrap; line-height: 1.5; } progress { width: 100%; }
        #b { display: flex; gap: 8px; flex-wrap: wrap; margin-top: 18px; }
        button { font: inherit; padding: 6px 14px; border-radius: 7px; border: 1px solid #8884; background: transparent; color: inherit; cursor: pointer; }
        button.primary { background: var(--accent); border-color: var(--accent); color: white; font-weight: 600; }
        details { margin-top: 18px; opacity: .8; } summary { cursor: pointer; font-size: 12px; }
        pre { white-space: pre-wrap; font: 11px ui-monospace, monospace; max-height: 35vh; overflow: auto; }
        </style><main id="m"><h1 id="t"></h1><progress id="p" max="1"></progress><div id="d"></div><div id="b"></div>
        <details id="l"><summary>Details for troubleshooting</summary><pre id="lt"></pre></details></main>
        <script>
        function update(title, detail, progress, problem, buttons, log) {
          document.getElementById("t").textContent = title;
          document.getElementById("d").textContent = detail;
          const p = document.getElementById("p");
          p.style.display = progress === null ? "none" : "block";
          if (progress !== null) p.value = progress;
          const b = document.getElementById("b");
          b.replaceChildren(...buttons.map((x) => {
            const e = document.createElement("button");
            e.textContent = x.title;
            if (x.primary) e.className = "primary";
            e.onclick = () => window.webkit.messageHandlers.ollo.postMessage({ statusAction: x.id });
            return e;
          }));
          document.getElementById("l").style.display = log ? "block" : "none";
          document.getElementById("lt").textContent = log;
        }
        \(call);
        </script>
        """
        web.loadHTMLString(html, baseURL: nil)
    }

    // MARK: Staying on the server; everything else opens in the browser

    private func isServer(_ url: URL?) -> Bool {
        guard let server, let url, let scheme = url.scheme?.lowercased() else { return false }
        return scheme == server.scheme && url.host?.lowercased() == server.host?.lowercased() && url.port == server.port
    }

    func webView(_ webView: WKWebView, decidePolicyFor action: WKNavigationAction,
                 decisionHandler: @escaping @MainActor (WKNavigationActionPolicy) -> Void) {
        if action.shouldPerformDownload { return decisionHandler(.download) }
        let url = action.request.url
        let scheme = url?.scheme?.lowercased() ?? ""
        if isServer(url) || ["about", "blob", "data"].contains(scheme) { return decisionHandler(.allow) }
        if action.targetFrame?.isMainFrame ?? true, let url, ["http", "https", "mailto"].contains(scheme) {
            NSWorkspace.shared.open(url)
        }
        decisionHandler(.cancel)
    }

    func webView(_ webView: WKWebView, decidePolicyFor response: WKNavigationResponse,
                 decisionHandler: @escaping @MainActor (WKNavigationResponsePolicy) -> Void) {
        decisionHandler(response.canShowMIMEType ? .allow : .download)
    }

    /// target="_blank" links (the Trax console, links in notes) open in the default browser.
    func webView(_ webView: WKWebView, createWebViewWith configuration: WKWebViewConfiguration,
                 for action: WKNavigationAction, windowFeatures: WKWindowFeatures) -> WKWebView? {
        if let url = action.request.url, ["http", "https", "mailto"].contains(url.scheme?.lowercased() ?? "") {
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

    func webViewWebContentProcessDidTerminate(_ webView: WKWebView) { if server != nil { reload() } }

    // MARK: The microphone, for the server's page only

    func webView(_ webView: WKWebView, requestMediaCapturePermissionFor origin: WKSecurityOrigin,
                 initiatedByFrame frame: WKFrameInfo, type: WKMediaCaptureType,
                 decisionHandler: @escaping @MainActor (WKPermissionDecision) -> Void) {
        guard let server else { return decisionHandler(.deny) }
        let ours = origin.protocol == server.scheme && origin.host.lowercased() == server.host?.lowercased()
            && (origin.port == (server.port ?? 0) || (origin.port == 0 && server.port == nil))
        decisionHandler(ours && type == .microphone ? .grant : .deny)
    }

    // MARK: confirm(), alert() and file pickers, as a browser has them

    func webView(_ webView: WKWebView, runJavaScriptAlertPanelWithMessage message: String,
                 initiatedByFrame frame: WKFrameInfo, completionHandler: @escaping @MainActor () -> Void) {
        let alert = NSAlert()
        alert.messageText = message
        alert.beginSheetModal(for: window) { _ in completionHandler() }
    }

    func webView(_ webView: WKWebView, runJavaScriptConfirmPanelWithMessage message: String,
                 initiatedByFrame frame: WKFrameInfo, completionHandler: @escaping @MainActor (Bool) -> Void) {
        let alert = NSAlert()
        alert.messageText = message
        alert.addButton(withTitle: "OK")
        alert.addButton(withTitle: "Cancel")
        alert.beginSheetModal(for: window) { completionHandler($0 == .alertFirstButtonReturn) }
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
private final class WeakHandler: NSObject, WKScriptMessageHandler {
    weak var target: (any WKScriptMessageHandler)?
    init(_ target: any WKScriptMessageHandler) { self.target = target }
    func userContentController(_ c: WKUserContentController, didReceive message: WKScriptMessage) {
        target?.userContentController(c, didReceive: message)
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
}
