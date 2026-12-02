import AppKit

// Before anything is written: every file the app, the server and the sync job make is the owner's only.
Storage.restrictNewFiles()

MainActor.assumeIsolated {
    let app = NSApplication.shared
    let delegate = AppDelegate()
    app.delegate = delegate
    app.run()
}
