import Foundation

/// What the speech tools' download fetches, shown before it starts: each item with the host it comes from and its
/// size, the total, where it goes, and that every file is checked against a pinned SHA-256.
struct DownloadPlan {
    struct Line {
        let title: String
        let host: String
        let bytes: Int64
    }

    let items: [Line]
    let destination: URL

    var total: Int64 { items.reduce(0) { $0 + $1.bytes } }

    func size(_ bytes: Int64) -> String {
        ByteCountFormatter.string(fromByteCount: bytes, countStyle: .file)
    }

    var text: String {
        let lines = items.map { "• \($0.title): \(size($0.bytes)), from \($0.host)" }.joined(separator: "\n")
        let home = FileManager.default.homeDirectoryForCurrentUser.path
        let folder = destination.path.hasPrefix(home) ? "~" + destination.path.dropFirst(home.count) : destination.path
        return """
        To transcribe on this Mac, Ollo needs these, \(size(total)) in all:
        \(lines)

        They go in \(folder). Every file is checked against a SHA-256 hash pinned in the app, and nothing is \
        installed or run unless all of them match.
        """
    }
}
