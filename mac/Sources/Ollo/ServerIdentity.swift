import CryptoKit
import Foundation

/// Checks that the server on Ollo's port is ours before anything sends it a key: something else could be listening
/// on 127.0.0.1:<port> (another app, another user's process) and would answer a health check just as well. The app
/// sends a random nonce, never a key, to POST /identity, and the server answers with HMAC-SHA256 of
/// "ollo-identity:" + nonce under the user key, which only something holding that key can make. Checked after
/// every start and restart, before the page is loaded or the sync job started.
enum ServerIdentity {
    struct Failure: LocalizedError {
        let message: String
        var errorDescription: String? { message }
    }

    /// 32 random bytes, in base64url without padding (43 characters).
    static func nonce() -> String {
        var bytes = [UInt8](repeating: 0, count: 32)
        precondition(SecRandomCopyBytes(kSecRandomDefault, bytes.count, &bytes) == errSecSuccess)
        return base64url(Data(bytes))
    }

    /// What the server should answer: base64url of HMAC-SHA256(key = the key's UTF-8, message = "ollo-identity:" + nonce).
    static func proof(key: String, nonce: String) -> String {
        let mac = HMAC<SHA256>.authenticationCode(for: Data("ollo-identity:\(nonce)".utf8), using: SymmetricKey(data: Data(key.utf8)))
        return base64url(Data(mac))
    }

    static func base64url(_ data: Data) -> String {
        data.base64EncodedString().replacingOccurrences(of: "+", with: "-").replacingOccurrences(of: "/", with: "_")
            .replacingOccurrences(of: "=", with: "")
    }

    /// Asks the server at `server` to prove it holds `key` (the user key). Throws when it can't, or doesn't answer;
    /// the key itself never leaves the app here.
    static func verify(server: URL, key: String, session: URLSession = .shared) async throws {
        let nonce = nonce()
        var request = URLRequest(url: server.appendingPathComponent("identity"))
        request.httpMethod = "POST"
        request.timeoutInterval = 5
        request.setValue("application/json", forHTTPHeaderField: "Content-Type")
        request.httpBody = try JSONSerialization.data(withJSONObject: ["nonce": nonce, "key": "user"])
        let answer: [String: Any]?
        do {
            let (data, response) = try await session.data(for: request)
            answer = (response as? HTTPURLResponse)?.statusCode == 200 ? try? JSONSerialization.jsonObject(with: data) as? [String: Any] : nil
        } catch {
            throw Failure(message: "Ollo's server didn't answer when asked to prove it's yours, so it wasn't given your key. Try again.")
        }
        guard let answered = answer?["proof"] as? String, same(answered, proof(key: key, nonce: nonce)) else {
            throw Failure(message: "Something on port \(server.port.map(String.init) ?? "") answered, but it isn't your Ollo server: it couldn't prove it holds your key, so Ollo sent it nothing. Quit whatever else uses that port, or choose another port in Settings → General, then try again.")
        }
    }

    /// Compares two proofs in constant time.
    static func same(_ a: String, _ b: String) -> Bool {
        let x = Array(a.utf8), y = Array(b.utf8)
        guard x.count == y.count else { return false }
        return zip(x, y).reduce(0) { $0 | ($1.0 ^ $1.1) } == 0
    }
}
