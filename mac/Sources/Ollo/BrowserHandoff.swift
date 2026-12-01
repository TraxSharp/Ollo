import Foundation

/// Open in Browser signs the browser in without the user key in any address (a browser keeps addresses in its
/// history, and may sync it): the app asks the server for a one-time code with the key (POST /key-handoff), and opens
/// the page at #handoff=<code>; the page swaps the code for the key, once (web/src/key.ts). A code is good for one
/// use within a minute, so one left in the history opens nothing.
enum BrowserHandoff {
    /// The request for a code: the user key goes in a header, as for any request to the server.
    static func request(server: URL, userKey: String) -> URLRequest {
        var r = URLRequest(url: server.appendingPathComponent("key-handoff"))
        r.httpMethod = "POST"
        r.setValue(userKey, forHTTPHeaderField: "X-Api-Key")
        r.cachePolicy = .reloadIgnoringLocalCacheData
        r.timeoutInterval = 10
        return r
    }

    /// The code in the server's answer, `{"code":"…"}`: 43 URL-safe characters (32 random bytes), or nil.
    static func code(from data: Data) -> String? {
        guard let answer = try? JSONSerialization.jsonObject(with: data) as? [String: Any], let code = answer["code"] as? String,
              code.range(of: "^[A-Za-z0-9_-]{43}$", options: .regularExpression) != nil else { return nil }
        return code
    }

    /// The page to open: with the code, or without one (the page then asks for the key).
    static func page(_ server: URL, code: String?) -> URL {
        guard var parts = URLComponents(url: server, resolvingAgainstBaseURL: false) else { return server }
        parts.path = "/"
        parts.fragment = code.map { "handoff=" + $0 }
        return parts.url ?? server
    }

    /// A code from the server, or nil if it couldn't give one (an older server, or it isn't answering).
    static func mint(server: URL, userKey: String) async -> String? {
        guard let (data, response) = try? await URLSession.shared.data(for: request(server: server, userKey: userKey)),
              (response as? HTTPURLResponse)?.statusCode == 200 else { return nil }
        return code(from: data)
    }
}
