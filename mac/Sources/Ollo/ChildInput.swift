import Foundation

/// Hands text to a child process on its standard input: a key to the server or the sync job, a token to git.
///
/// A child can exit before it reads (git refusing at once, a server that failed to start). Writing to its pipe then
/// raises SIGPIPE, which ends Ollo itself, and the old `FileHandle.write(_:)` raises an exception on the error. So
/// SIGPIPE is ignored for the whole process (once), and the write reports the failure instead.
enum ChildInput {
    private static let ignoreSIGPIPE: Void = { signal(SIGPIPE, SIG_IGN) }()

    /// Writes `text` and closes the pipe. False when the child had already gone.
    @discardableResult
    static func send(_ text: String, to pipe: Pipe) -> Bool {
        _ = ignoreSIGPIPE
        let handle = pipe.fileHandleForWriting
        defer { try? handle.close() }
        do {
            try handle.write(contentsOf: Data(text.utf8))
            return true
        } catch {
            return false
        }
    }
}
