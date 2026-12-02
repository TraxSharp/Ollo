import Darwin
import Foundation

/// A tiny HTTP server on 127.0.0.1 for the tests: it records every request it gets, whole, and answers each with
/// `answer`. One connection at a time, one request per connection.
final class TestHTTPServer: @unchecked Sendable {
    struct Answer {
        var status = 200
        var headers: [String: String] = [:]
        var body = ""
    }

    let port: UInt16
    private let fd: Int32
    private let lock = NSLock()
    private var got: [String] = []
    private let answer: @Sendable (String) -> Answer

    init(answer: @escaping @Sendable (String) -> Answer) throws {
        self.answer = answer
        let (fd, port) = try Self.listener()
        self.fd = fd
        self.port = port
        Thread.detachNewThread { [self] in serve() }
    }

    /// A socket listening on 127.0.0.1, on a port of its own, and that port.
    static func listener() throws -> (Int32, UInt16) {
        let fd = socket(AF_INET, SOCK_STREAM, 0)
        var on: Int32 = 1
        setsockopt(fd, SOL_SOCKET, SO_REUSEADDR, &on, socklen_t(MemoryLayout<Int32>.size))
        var addr = sockaddr_in()
        addr.sin_family = sa_family_t(AF_INET)
        addr.sin_port = 0
        addr.sin_addr.s_addr = inet_addr("127.0.0.1")
        let bound = withUnsafePointer(to: &addr) {
            $0.withMemoryRebound(to: sockaddr.self, capacity: 1) { bind(fd, $0, socklen_t(MemoryLayout<sockaddr_in>.size)) }
        }
        guard bound == 0, listen(fd, 8) == 0 else { close(fd); throw POSIXError(.EADDRINUSE) }
        var len = socklen_t(MemoryLayout<sockaddr_in>.size)
        withUnsafeMutablePointer(to: &addr) {
            $0.withMemoryRebound(to: sockaddr.self, capacity: 1) { _ = getsockname(fd, $0, &len) }
        }
        return (fd, UInt16(bigEndian: addr.sin_port))
    }

    var url: URL { URL(string: "http://127.0.0.1:\(port)")! }

    /// Every request so far, headers and body.
    var requests: [String] { lock.withLock { got } }

    func stop() {
        shutdown(fd, SHUT_RDWR)
        close(fd)
    }

    private func serve() {
        while true {
            let client = accept(fd, nil, nil)
            guard client >= 0 else { return }
            let request = read(client)
            lock.withLock { got.append(request) }
            let a = answer(request)
            var head = "HTTP/1.1 \(a.status) X\r\nContent-Length: \(a.body.utf8.count)\r\nConnection: close\r\n"
            for (k, v) in a.headers { head += "\(k): \(v)\r\n" }
            let bytes = Array((head + "\r\n" + a.body).utf8)
            _ = bytes.withUnsafeBytes { write(client, $0.baseAddress, $0.count) }
            close(client)
        }
    }

    private func read(_ client: Int32) -> String {
        var data = [UInt8]()
        var buffer = [UInt8](repeating: 0, count: 4096)
        while true {
            let n = Darwin.read(client, &buffer, buffer.count)
            if n <= 0 { break }
            data += buffer[0..<n]
            let text = String(decoding: data, as: UTF8.self)
            guard let end = text.range(of: "\r\n\r\n") else { continue }
            let length = text[..<end.lowerBound].split(separator: "\r\n")
                .first { $0.lowercased().hasPrefix("content-length:") }
                .flatMap { Int($0.split(separator: ":")[1].trimmingCharacters(in: .whitespaces)) } ?? 0
            if text[end.upperBound...].utf8.count >= length { break }
        }
        return String(decoding: data, as: UTF8.self)
    }
}
