import AppKit

/// Asks before the speech tools are downloaded, showing what comes from where (DownloadPlan). Not Now leaves Ollo
/// working for everything but transcription; Settings → AI Models offers the download again.
@MainActor
enum SpeechDownloadQuestion {
    /// Whether the person chose Download.
    static func ask() -> Bool {
        let alert = NSAlert()
        alert.messageText = "Download the speech tools?"
        alert.informativeText = SpeechTools.plan.text + """


        Not Now: Ollo works for everything but transcription, and Settings → AI Models downloads them later.
        """
        alert.addButton(withTitle: "Download")
        alert.addButton(withTitle: "Not Now")
        NSApp.activate()
        return alert.runModal() == .alertFirstButtonReturn
    }
}
