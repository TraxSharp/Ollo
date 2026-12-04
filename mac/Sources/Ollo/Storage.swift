import AppKit
import ServiceManagement

/// What Ollo keeps on this Mac, how much room each part takes, and removing it: the speech tools, the meetings, the
/// logs, or everything (Uninstall). The notes folder (~/Ollo) and keys kept in a password manager are the person's and
/// are never removed here; Ollo's own Keychain items (its keys, and a notes repo token it saved) go with Uninstall.
enum Storage {
    static let olloFolder = Flavor.home.appendingPathComponent("Ollo", isDirectory: true)
    static let notes = olloFolder.appendingPathComponent("notes", isDirectory: true)
    static let lmStudioModels = FileManager.default.homeDirectoryForCurrentUser.appendingPathComponent(".lmstudio/models", isDirectory: true)

    /// ~/Ollo and the folders in it that Ollo and the sync job use.
    static func folders(home: URL) -> [URL] {
        let root = home.appendingPathComponent("Ollo", isDirectory: true)
        return [root] + ["inbox", "notes", "refused", "sent"].map { root.appendingPathComponent($0, isDirectory: true) }
    }

    /// Makes ~/Ollo and its folders for their owner only (0700), and tightens any that are looser: recordings and
    /// notes on their way are nobody else's on this Mac. What is inside keeps its own modes; the folder already
    /// keeps others out.
    static func secureFolders(home: URL = Flavor.home) {
        let fm = FileManager.default
        for folder in folders(home: home) {
            try? fm.createDirectory(at: folder, withIntermediateDirectories: true, attributes: [.posixPermissions: 0o700])
            let mode = ((try? fm.attributesOfItem(atPath: folder.path)[.posixPermissions]) as? NSNumber)?.intValue
            if let mode, mode != 0o700 { try? fm.setAttributes([.posixPermissions: 0o700], ofItemAtPath: folder.path) }
        }
    }

    /// Files the app makes from now on are its owner's only (umask 077), and so are those of the server and the sync
    /// job, which inherit it. Called first thing at launch.
    static func restrictNewFiles() { umask(0o077) }

    /// The bytes a folder takes on disk (0 if it isn't there). Off the main thread: a big folder takes a moment.
    static func size(_ url: URL) async -> Int64 {
        await Task.detached(priority: .utility) { sizeNow(url) }.value
    }

    private nonisolated static func sizeNow(_ url: URL) -> Int64 {
        guard let walk = FileManager.default.enumerator(at: url, includingPropertiesForKeys: [.totalFileAllocatedSizeKey, .isRegularFileKey]) else { return 0 }
        var total: Int64 = 0
        while let file = walk.nextObject() as? URL {
            let values = try? file.resourceValues(forKeys: [.totalFileAllocatedSizeKey, .isRegularFileKey])
            if values?.isRegularFile == true { total += Int64(values?.totalFileAllocatedSize ?? 0) }
        }
        return total
    }

    static func text(_ bytes: Int64) -> String {
        bytes == 0 ? "nothing" : ByteCountFormatter.string(fromByteCount: bytes, countStyle: .file)
    }

    static func exists(_ url: URL) -> Bool { FileManager.default.fileExists(atPath: url.path) }

    static func reveal(_ url: URL) {
        if exists(url) {
            NSWorkspace.shared.activateFileViewerSelecting([url])
        } else {
            NSWorkspace.shared.open(url.deletingLastPathComponent())
        }
    }

    /// Opens the notes folder as an Obsidian vault (Obsidian asks to add it the first time), or Obsidian's site if it
    /// isn't installed.
    @MainActor
    static func openNotesInObsidian() {
        try? FileManager.default.createDirectory(at: notes, withIntermediateDirectories: true)
        if NSWorkspace.shared.urlForApplication(withBundleIdentifier: "md.obsidian") != nil {
            var parts = URLComponents()
            parts.scheme = "obsidian"
            parts.host = "open"
            parts.queryItems = [URLQueryItem(name: "path", value: notes.path)]
            if let url = parts.url { NSWorkspace.shared.open(url) }
        } else {
            let alert = NSAlert()
            alert.messageText = "Obsidian isn't installed"
            alert.informativeText = "Obsidian is a free notes app. Ollo saves each meeting's notes in \(notes.path); open that folder in Obsidian (as a vault) to read and link them."
            alert.addButton(withTitle: "Get Obsidian")
            alert.addButton(withTitle: "Show the Notes in Finder")
            alert.addButton(withTitle: "Cancel")
            switch alert.runModal() {
            case .alertFirstButtonReturn: NSWorkspace.shared.open(URL(string: "https://obsidian.md")!)
            case .alertSecondButtonReturn: reveal(notes)
            default: break
            }
        }
    }

    static func remove(_ url: URL) {
        try? FileManager.default.removeItem(at: url)
    }

    static func removeAll(_ urls: [URL]) { urls.forEach(remove) }

    /// Everything the app put on this Mac apart from the person's own files, and its settings; then the app goes to
    /// the Trash. The sync job is turned back on if the app turned it off. `meetings` also removes the meetings.
    /// Its keys in the Keychain go (the GitHub and Jira tokens too), and so does the notes repo's token if the app saved it (VaultGit).
    @MainActor
    static func uninstall(deletingMeetings meetings: Bool) async {
        try? await SMAppService.mainApp.unregister()
        Keychain.delete()
        Keychain.deleteGitHub()
        Keychain.deleteJira()
        if let remote = await VaultGit.notes.remote() { await VaultGit.notes.forgetToken(remote) }
        HotKeys.shared.suspend()
        if UserDefaults.standard.bool(forKey: "TurnedOffSyncAgent") { SyncJob.enableAgent() }
        remove(Paths.stt)
        remove(Paths.logs)
        remove(Paths.serverPid)
        if let id = Bundle.main.bundleIdentifier { removeAll(leftovers(home: FileManager.default.homeDirectoryForCurrentUser, id: id)) }
        if meetings {
            remove(Paths.support)
        } else {
            // Keep the meetings where a reinstalled Ollo finds them again.
            for item in (try? FileManager.default.contentsOfDirectory(at: Paths.support, includingPropertiesForKeys: nil)) ?? []
                where item.lastPathComponent != Paths.data.lastPathComponent { remove(item) }
        }
        if let id = Bundle.main.bundleIdentifier { UserDefaults.standard.removePersistentDomain(forName: id) }
        NSWorkspace.shared.recycle([Bundle.main.bundleURL]) { _, _ in
            Task { @MainActor in NSApp.terminate(nil) }
        }
    }

    /// What WebKit and URLSession keep for the app outside its own folders: the page's storage (the recorder's
    /// IndexedDB among it), its caches, and URLSession's cookies and cache.
    static func leftovers(home: URL, id: String) -> [URL] {
        let library = home.appendingPathComponent("Library", isDirectory: true)
        return ["WebKit/\(id)", "Caches/\(id)", "HTTPStorages/\(id)", "HTTPStorages/\(id).binarycookies"]
            .map { library.appendingPathComponent($0) }
    }

    /// Clears the logs in `folder`: the ones being written are emptied, the older halves (.1) removed.
    static func clearLogs(in folder: URL) {
        for name in ["server.log", "sync.log", "app.log"] {
            try? FileHandle(forWritingTo: folder.appendingPathComponent(name)).truncate(atOffset: 0)
            remove(folder.appendingPathComponent(name + ".1"))
        }
    }

    /// What Uninstall leaves on this Mac, said plainly so nobody thinks it's all gone.
    static func keptOnUninstall(notes: String) -> String {
        """
        Kept: your notes (\(notes)) and, if you connected a repo, its git history there and on the server, which \
        holds every note it ever had; LM Studio or Ollama with their models, and LM Studio's logs (~/.lmstudio/server-logs), \
        which can hold what Ollo sent it; and your backups, such as Time Machine, which keep what they copied. Your \
        meetings stay too unless you tick the box, so reinstalling finds them again.
        """
    }

    /// What Uninstall does with the keys, by where they're kept.
    static func keysOnUninstall(_ source: KeySource) -> String {
        switch source {
        case .keychain: "Ollo's two keys in this Mac's Keychain (“Ollo user key” and “Ollo sync key”) are removed."
        case .command: "Your keys in your password manager stay: Ollo only ever read them, with your commands. Any Ollo keys in this Mac's Keychain are removed."
        case .nothing: "Ollo's keys were never stored on this Mac. Any Ollo keys in this Mac's Keychain are removed."
        }
    }

    /// What Uninstall does with the notes repo's login, or nil when there is none to speak of (no repo, or SSH).
    static func gitTokenOnUninstall(remote: String?, appSaved: Bool) -> String? {
        guard let remote, VaultGit.isHTTPS(remote) else { return nil }
        let shown = VaultGit.display(remote)
        return appSaved
            ? "The access token for \(shown) that Ollo saved in the Keychain is removed; the repo and the notes folder's link to it stay."
            : "The git login for \(URL(string: shown)?.host ?? shown) stays in your Keychain: Ollo didn't save it."
    }
}
