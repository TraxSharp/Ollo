import Foundation

/// One run of a key command (KeyCommand): `/bin/sh -c`, no stdin, both outputs collected as they come. It ends when
/// the shell has exited and both outputs are closed, or a second after the shell exits (something it started in the
/// background may keep them open), or at the timeout, when the shell is stopped.
final class KeyCommandRun: @unchecked Sendable {
    struct Result {
        let out: Data
        let err: Data
        let status: Int32
        let timedOut: Bool
    }

    private let process = Process()
    private let outPipe = Pipe()
    private let errPipe = Pipe()
    private let lock = NSLock()
    private var out = Data()
    private var err = Data()
    private var openOutputs = 2
    private var status: Int32?
    private var continuation: CheckedContinuation<Result, Error>?

    init(command: String, environment: [String: String]) {
        process.executableURL = URL(fileURLWithPath: "/bin/sh")
        process.arguments = ["-c", command]
        process.environment = environment
        process.standardInput = FileHandle.nullDevice
        process.standardOutput = outPipe
        process.standardError = errPipe
    }

    func finish(timeout: TimeInterval) async throws -> Result {
        try await withCheckedThrowingContinuation { (c: CheckedContinuation<Result, Error>) in
            lock.withLock { continuation = c }
            collect(outPipe.fileHandleForReading, isOut: true)
            collect(errPipe.fileHandleForReading, isOut: false)
            process.terminationHandler = { [self] p in
                p.terminationHandler = nil // it held this run
                lock.withLock { status = p.terminationStatus }
                complete(timedOut: false, onlyIfClosed: true)
                DispatchQueue.global().asyncAfter(deadline: .now() + 1) { self.complete(timedOut: false) }
            }
            do {
                try process.run()
            } catch {
                fail(KeyCommand.Failure(message: "Ollo couldn't run the command (\(error.localizedDescription))."))
                return
            }
            DispatchQueue.global().asyncAfter(deadline: .now() + timeout) { [self] in
                guard lock.withLock({ continuation != nil }) else { return }
                stop()
                complete(timedOut: true)
            }
        }
    }

    /// Reads `handle` as data arrives, until it closes.
    private func collect(_ handle: FileHandle, isOut: Bool) {
        handle.readabilityHandler = { [self] h in
            let data = h.availableData
            if data.isEmpty {
                h.readabilityHandler = nil
                lock.withLock { openOutputs -= 1 }
                complete(timedOut: false, onlyIfClosed: true)
            } else {
                lock.withLock { isOut ? out.append(data) : err.append(data) }
            }
        }
    }

    /// SIGTERM, then SIGKILL two seconds later if the shell is still there.
    private func stop() {
        guard process.isRunning else { return }
        process.terminate()
        let pid = process.processIdentifier
        DispatchQueue.global().asyncAfter(deadline: .now() + 2) { [self] in
            if process.isRunning { kill(pid, SIGKILL) }
        }
    }

    /// Hands the result over, once. `onlyIfClosed`: only when the shell has exited and both outputs are closed.
    private func complete(timedOut: Bool, onlyIfClosed: Bool = false) {
        let taken: (CheckedContinuation<Result, Error>, Result)? = lock.withLock {
            guard let c = continuation else { return nil }
            if !timedOut && status == nil { return nil }
            if onlyIfClosed && openOutputs > 0 { return nil }
            continuation = nil
            return (c, Result(out: out, err: err, status: status ?? -1, timedOut: timedOut))
        }
        guard let (c, result) = taken else { return }
        outPipe.fileHandleForReading.readabilityHandler = nil
        errPipe.fileHandleForReading.readabilityHandler = nil
        c.resume(returning: result)
    }

    private func fail(_ error: Error) {
        let c = lock.withLock { () -> CheckedContinuation<Result, Error>? in
            defer { continuation = nil }
            return continuation
        }
        c?.resume(throwing: error)
    }
}
