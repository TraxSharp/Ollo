import AppKit
import Sparkle

/// Updates, with Sparkle: Check for Updates…, and checking on its own (Settings → General). It reads the feed in
/// Info.plist (SUFeedURL: the latest GitHub release's appcast.xml) and installs only an update signed with the key
/// whose public half a release build carries (SUPublicEDKey, from mac/Resources/sparkle-public-key.txt). A build
/// without that key, such as one made for this Mac, has updates off and says so.
@MainActor
final class Updater {
    private let controller: SPUStandardUpdaterController?

    init(info: [String: Any] = Bundle.main.infoDictionary ?? [:]) {
        // Sparkle asks on the second launch whether to check on its own, "Check Automatically" first.
        controller = Self.isConfigured(info)
            ? SPUStandardUpdaterController(startingUpdater: true, updaterDelegate: nil, userDriverDelegate: nil)
            : nil
    }

    /// Whether this build can update itself.
    var isOn: Bool { controller != nil }

    /// Checking for updates on its own, about once a day.
    var checksAutomatically: Bool {
        get { controller?.updater.automaticallyChecksForUpdates ?? false }
        set { controller?.updater.automaticallyChecksForUpdates = newValue }
    }

    func checkForUpdates() {
        guard let controller else {
            let alert = NSAlert()
            alert.messageText = "This copy of Ollo doesn't update itself."
            alert.informativeText = "It was built without the key that release updates are signed with. Download the latest release from github.com/TraxSharp/Ollo/releases, or build it again."
            NSApp.activate()
            alert.runModal()
            return
        }
        NSApp.activate()
        controller.checkForUpdates(nil)
    }

    /// Updates are on with a feed and a public key to check updates against.
    nonisolated static func isConfigured(_ info: [String: Any]) -> Bool {
        let present = { (key: String) in !((info[key] as? String)?.trimmingCharacters(in: .whitespaces).isEmpty ?? true) }
        return present("SUFeedURL") && present("SUPublicEDKey")
    }
}
