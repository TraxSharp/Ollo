import AppKit
import ServiceManagement

/// One process: the window (MainWindow) and the menu bar item. Quitting the window leaves the menu bar item; Quit in
/// either menu ends both.
@MainActor
final class AppDelegate: NSObject, NSApplicationDelegate, NSMenuDelegate {
    private var main: MainWindow?
    private var statusItem: NSStatusItem!
    private let loginItem = NSMenuItem(title: "Open at Login", action: #selector(toggleLogin), keyEquivalent: "")

    func applicationDidFinishLaunching(_ notification: Notification) {
        NSApp.mainMenu = mainMenu()
        statusItem = NSStatusBar.system.statusItem(withLength: NSStatusItem.squareLength)
        let mark = Bundle.main.url(forResource: "MenuBar", withExtension: "svg").flatMap(NSImage.init(contentsOf:))
            ?? NSImage(systemSymbolName: "waveform", accessibilityDescription: "Ollo")
        mark?.size = NSSize(width: 18, height: 18)
        mark?.isTemplate = true // drawn in the menu bar's own color, light or dark
        mark?.accessibilityDescription = "Ollo"
        statusItem.button?.image = mark
        statusItem.menu = statusMenu()

        guard let server = Config.resolveServer() else { NSApp.terminate(nil); return }
        main = MainWindow(server: server)
        // Opened at login: just the menu bar item. Opened by hand: the window too.
        if SMAppService.mainApp.status == .enabled && launchedAtLogin() {
            NSApp.setActivationPolicy(.accessory)
        } else {
            main?.show()
        }
    }

    func applicationShouldTerminateAfterLastWindowClosed(_ sender: NSApplication) -> Bool { false }

    /// Clicking the Dock icon (or opening the app again) brings the window back.
    func applicationShouldHandleReopen(_ sender: NSApplication, hasVisibleWindows flag: Bool) -> Bool {
        main?.show()
        return true
    }

    private func launchedAtLogin() -> Bool {
        guard let event = NSAppleEventManager.shared().currentAppleEvent else { return false }
        return event.eventID == kAEOpenApplication
            && event.paramDescriptor(forKeyword: keyAEPropData)?.enumCodeValue == keyAELaunchedAsLogInItem
    }

    // MARK: Actions

    @objc func openWindow() { main?.show() }

    @objc func openInBrowser() {
        if let url = main?.server { NSWorkspace.shared.open(url) }
    }

    @objc func reload() { main?.reload() }

    @objc func changeServer() {
        guard let url = Config.askForServer(), url != main?.server else { return }
        main?.window.orderOut(nil)
        main = MainWindow(server: url)
        main?.show()
    }

    @objc func toggleLogin() {
        let service = SMAppService.mainApp
        do {
            if service.status == .enabled { try service.unregister() } else { try service.register() }
        } catch {
            let alert = NSAlert(error: error)
            alert.runModal()
        }
        if service.status == .requiresApproval { SMAppService.openSystemSettingsLoginItems() }
    }

    func menuNeedsUpdate(_ menu: NSMenu) {
        loginItem.state = SMAppService.mainApp.status == .enabled ? .on : .off
    }

    // MARK: Menus

    private func statusMenu() -> NSMenu {
        let menu = NSMenu()
        menu.delegate = self
        menu.addItem(withTitle: "Open Ollo", action: #selector(openWindow), keyEquivalent: "")
        menu.addItem(withTitle: "Open in Browser", action: #selector(openInBrowser), keyEquivalent: "")
        menu.addItem(.separator())
        loginItem.target = self
        menu.addItem(loginItem)
        menu.addItem(withTitle: "Change Server…", action: #selector(changeServer), keyEquivalent: "")
        menu.addItem(.separator())
        menu.addItem(withTitle: "Quit Ollo", action: #selector(NSApplication.terminate(_:)), keyEquivalent: "q")
        for item in menu.items where item.action != #selector(NSApplication.terminate(_:)) && item.target == nil {
            item.target = self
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
        let appLogin = item("Open at Login", #selector(toggleLogin), "", target: self)
        submenu("Ollo", [
            item("About Ollo", #selector(NSApplication.orderFrontStandardAboutPanel(_:)), ""),
            .separator(),
            appLogin,
            item("Change Server…", #selector(changeServer), "", target: self),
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
        bar.items.first?.submenu?.delegate = self
        appMenuLogin = appLogin
        return bar
    }

    private var appMenuLogin: NSMenuItem?

    func menuWillOpen(_ menu: NSMenu) {
        let on: NSControl.StateValue = SMAppService.mainApp.status == .enabled ? .on : .off
        loginItem.state = on
        appMenuLogin?.state = on
    }
}
