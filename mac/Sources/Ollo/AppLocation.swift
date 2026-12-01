import AppKit

/// Where the app runs from. Opened straight from its disk image, or from a translocated copy (macOS runs a
/// quarantined app from a random read-only folder until it is moved), it can't update itself, and opening at login
/// would point at a copy that is gone after a restart. So it offers to move itself to Applications.
@MainActor
enum AppLocation {
    /// Whether an app at `path` runs from a disk image (or any other volume) or a translocated copy.
    nonisolated static func needsMove(_ path: String) -> Bool {
        path.hasPrefix("/Volumes/") || path.contains("/AppTranslocation/")
    }

    /// Offers the move, once per launch until it's declined for good. Whether the app is quitting to open again from
    /// Applications (the caller stops starting up).
    static func offerMove() -> Bool {
        let bundle = Bundle.main.bundleURL
        guard needsMove(bundle.path), !UserDefaults.standard.bool(forKey: "DontOfferMove") else { return false }
        let alert = NSAlert()
        alert.messageText = "Move Ollo to Applications?"
        alert.informativeText = "It's running from its disk image or a temporary copy macOS made. From there it can't update itself, and it can't open when you log in. Ollo copies itself to Applications and opens from there."
        alert.addButton(withTitle: "Move to Applications")
        alert.addButton(withTitle: "Not Now")
        alert.showsSuppressionButton = true
        alert.suppressionButton?.title = "Don't ask again"
        NSApp.activate()
        let answer = alert.runModal()
        if alert.suppressionButton?.state == .on { UserDefaults.standard.set(true, forKey: "DontOfferMove") }
        guard answer == .alertFirstButtonReturn else { return false }
        do {
            let moved = try copyToApplications(bundle)
            relaunch(moved)
            return true
        } catch {
            let failed = NSAlert()
            failed.messageText = "Ollo couldn't move itself to Applications."
            failed.informativeText = "\(error.localizedDescription)\n\nDrag Ollo from its disk image onto Applications in Finder instead."
            failed.runModal()
            return false
        }
    }

    /// Copies the app into /Applications, replacing (to the Trash) an older copy there, and clears the quarantine
    /// flag on the copy, as Finder's own move would, so macOS doesn't translocate it again. It was opened, and passed
    /// Gatekeeper, before this offer.
    private static func copyToApplications(_ bundle: URL) throws -> URL {
        let target = URL(fileURLWithPath: "/Applications", isDirectory: true).appendingPathComponent(bundle.lastPathComponent)
        let fm = FileManager.default
        if fm.fileExists(atPath: target.path) { try fm.trashItem(at: target, resultingItemURL: nil) }
        let ditto = Process()
        ditto.executableURL = URL(fileURLWithPath: "/usr/bin/ditto")
        ditto.arguments = [bundle.path, target.path] // keeps the framework's symlinks, which its signature covers
        try ditto.run()
        ditto.waitUntilExit()
        guard ditto.terminationStatus == 0 else {
            throw SpeechTools.Failure(message: "Copying it there failed (ditto exited \(ditto.terminationStatus)).")
        }
        try SpeechTools.clearQuarantine(target)
        return target
    }

    /// Opens the moved copy once this one has quit, and quits.
    private static func relaunch(_ app: URL) {
        let wait = Process()
        wait.executableURL = URL(fileURLWithPath: "/bin/sh")
        wait.arguments = ["-c", "while kill -0 \"$1\" 2>/dev/null; do sleep 0.2; done; /usr/bin/open \"$2\"", "sh",
                          "\(ProcessInfo.processInfo.processIdentifier)", app.path]
        try? wait.run()
        NSApp.terminate(nil)
    }
}
