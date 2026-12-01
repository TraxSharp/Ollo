import Foundation
import Testing
@testable import Ollo

/// Open in Browser: a one-time code in the address, never the user key.
@Suite struct BrowserHandoffTests {
    let server = URL(string: "https://ollo.example.ts.net")!
    let code = "abcdefghijklmnopqrstuvwxyzABCDEFGHIJ0123-_6"

    @Test func asksTheServerForACodeWithTheKeyInAHeader() {
        let r = BrowserHandoff.request(server: server, userKey: "KEY123")
        #expect(r.httpMethod == "POST")
        #expect(r.url?.absoluteString == "https://ollo.example.ts.net/key-handoff")
        #expect(r.value(forHTTPHeaderField: "X-Api-Key") == "KEY123")
        #expect(r.url?.absoluteString.contains("KEY123") == false)
    }

    @Test func takesOnlyACodeOfTheRightShape() {
        #expect(BrowserHandoff.code(from: Data(#"{"code":"\#(code)"}"#.utf8)) == code)
        for body in [#"{"code":"short"}"#, #"{"code":"\#(code)#x"}"#, #"{"key":"\#(code)"}"#, "not json"] {
            #expect(BrowserHandoff.code(from: Data(body.utf8)) == nil, "\(body)")
        }
    }

    @Test func opensThePageWithTheCodeOrWithNothing() {
        #expect(BrowserHandoff.page(server, code: code).absoluteString == "https://ollo.example.ts.net/#handoff=\(code)")
        #expect(BrowserHandoff.page(server, code: nil).absoluteString == "https://ollo.example.ts.net/")
        #expect(BrowserHandoff.page(URL(string: "http://127.0.0.1:5410")!, code: nil).absoluteString == "http://127.0.0.1:5410/")
    }
}
