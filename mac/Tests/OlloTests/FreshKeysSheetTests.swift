import AppKit
import Testing
@testable import Ollo

/// A key copied from the fresh-keys sheet is marked as a secret that shouldn't be kept: clipboard managers and
/// Universal Clipboard history skip it (nspasteboard.org).
@MainActor @Suite struct FreshKeysSheetTests {
    @Test func aCopiedKeyIsConcealedAndTransient() {
        let board = NSPasteboard(name: NSPasteboard.Name("ollo-tests-\(UUID().uuidString)"))
        defer { board.releaseGlobally() }
        FreshKeysSheet.copy("k3yk3yk3yk3yk3yk3yk3yk3yk3yk3yk3yk3yk3yk", to: board)
        #expect(board.string(forType: .string) == "k3yk3yk3yk3yk3yk3yk3yk3yk3yk3yk3yk3yk3yk")
        let types = board.types?.map(\.rawValue) ?? []
        #expect(types.contains("org.nspasteboard.ConcealedType"))
        #expect(types.contains("org.nspasteboard.TransientType"))
    }
}
