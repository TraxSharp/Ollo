import AppKit
import UniformTypeIdentifiers
import WebKit

/// The page, served by the Ollo server, in a window of its own. Closing the window only hides it: the page keeps
/// running (a recording in progress goes on) and the app stays in the menu bar.
@MainActor
final class MainWindow: NSObject, NSWindowDelegate, WKNavigationDelegate, WKUIDelegate, WKDownloadDelegate {
    let server: URL
    private(set) var window: NSWindow!
    private var web: WKWebView!
    private var loading = false

    init(server: URL) {
        self.server = server
        super.init()
        let config = WKWebViewConfiguration()
        config.mediaTypesRequiringUserActionForPlayback = []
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
        if web.url == nil && !loading { Task { await load() } }
        window.makeKeyAndOrderFront(nil)
        NSApp.activate()
    }

    var isVisible: Bool { window.isVisible }

    func windowShouldClose(_ sender: NSWindow) -> Bool {
        sender.orderOut(nil)
        NSApp.setActivationPolicy(.accessory) // back to the menu bar only
        return false
    }

    // MARK: Loading, with the user key from 1Password

    /// Reads the user key with `op read`, hands it to the page in memory, and (re)loads the page. Also ⌘R, so a key
    /// rotated in 1Password is picked up without restarting.
    func load() async {
        guard !loading else { return }
        loading = true
        defer { loading = false }
        let key: String
        do {
            key = try await OnePassword.read(Config.userKeyRef)
        } catch {
            showProblem("Ollo couldn't get your user key from 1Password.", detail: error.localizedDescription)
            return
        }
        guard key.count >= 32, key.allSatisfy({ $0.isASCII && ($0.isLetter || $0.isNumber) }) else {
            showProblem("The user key in 1Password doesn't look right.",
                        detail: "\(Config.userKeyRef) should be 40 letters and digits.")
            return
        }
        let scripts = web.configuration.userContentController
        scripts.removeAllUserScripts()
        scripts.addUserScript(WKUserScript(source: Self.handOver(key), injectionTime: .atDocumentStart, forMainFrameOnly: true))
        web.load(URLRequest(url: server))
    }

    func reload() { Task { await load() } }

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

    private func showProblem(_ title: String, detail: String) {
        let escape = { (s: String) in
            s.replacingOccurrences(of: "&", with: "&amp;").replacingOccurrences(of: "<", with: "&lt;").replacingOccurrences(of: ">", with: "&gt;")
        }
        let html = """
        <!doctype html><meta charset="utf-8"><style>
        :root { color-scheme: light dark; } body { font: 14px -apple-system; margin: 0; display: grid; place-items: center; height: 100vh; }
        main { max-width: 520px; padding: 24px; } h1 { font-size: 18px; } pre { white-space: pre-wrap; opacity: .75; font: 12px ui-monospace, monospace; }
        p.hint { opacity: .75; }
        </style><main><h1>\(escape(title))</h1><pre>\(escape(detail))</pre>
        <p class="hint">Fix it, then choose View → Reload (⌘R).</p></main>
        """
        web.loadHTMLString(html, baseURL: nil)
    }

    // MARK: Staying on the server; everything else opens in the browser

    private func isServer(_ url: URL?) -> Bool {
        guard let url, let scheme = url.scheme?.lowercased() else { return false }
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
        showProblem("Ollo can't reach \(server.host ?? "the server").",
                    detail: "\(error.localizedDescription)\n\nIs Tailscale connected?")
    }

    func webViewWebContentProcessDidTerminate(_ webView: WKWebView) { reload() }

    // MARK: The microphone, for the server's page only

    func webView(_ webView: WKWebView, requestMediaCapturePermissionFor origin: WKSecurityOrigin,
                 initiatedByFrame frame: WKFrameInfo, type: WKMediaCaptureType,
                 decisionHandler: @escaping @MainActor (WKPermissionDecision) -> Void) {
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
