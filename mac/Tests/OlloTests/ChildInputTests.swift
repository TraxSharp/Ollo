import Foundation
import Testing
@testable import Ollo

/// A child that exits before it reads its input must not take Ollo down with it (SIGPIPE).
@Suite struct ChildInputTests {
    @Test func aChildThatHasAlreadyExitedIsAFailureNotACrash() throws {
        let p = Process()
        p.executableURL = URL(fileURLWithPath: "/usr/bin/true")
        let pipe = Pipe()
        p.standardInput = pipe
        try p.run()
        p.waitUntilExit()
        // More than a pipe buffer, so the write can't just sit in the buffer of a reader that is gone.
        #expect(ChildInput.send(String(repeating: "k", count: 1 << 20), to: pipe) == false)
    }

    @Test func aChildThatReadsGetsAllOfIt() throws {
        let p = Process()
        p.executableURL = URL(fileURLWithPath: "/bin/cat")
        let input = Pipe(), output = Pipe()
        p.standardInput = input
        p.standardOutput = output
        try p.run()
        #expect(ChildInput.send("Sync=abc\nUser=def\n", to: input))
        let got = output.fileHandleForReading.readDataToEndOfFile()
        p.waitUntilExit()
        #expect(String(decoding: got, as: UTF8.self) == "Sync=abc\nUser=def\n")
    }
}
