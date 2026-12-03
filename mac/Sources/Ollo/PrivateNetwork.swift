import Darwin
import Foundation

/// Where the model server may be: this Mac or a private network, never the internet. The same table as the server's
/// (which also checks the address each connection resolves to): loopback, RFC 1918, IPv6 ULA (fc00::/7) and
/// link-local, Tailscale (100.64.0.0/10, fd7a:115c:a1e0::/48 and *.ts.net names), .local names and Docker's
/// host.docker.internal. Settings refuses any other address, and so does starting the server.
enum PrivateNetwork {
    /// Address ranges: the network and its prefix length.
    static let ranges: [(network: String, prefix: Int)] = [
        ("127.0.0.0", 8), ("10.0.0.0", 8), ("172.16.0.0", 12), ("192.168.0.0", 16), ("100.64.0.0", 10),
        ("::1", 128), ("fc00::", 7), ("fe80::", 10), ("fd7a:115c:a1e0::", 48),
    ]

    /// Names: exactly these, or ending in one of the suffixes.
    static let names = ["localhost", "host.docker.internal"]
    static let suffixes = [".ts.net", ".local"]

    /// An http(s) address whose host is allowed.
    static func allows(url text: String) -> Bool {
        guard let parts = URLComponents(string: text.trimmingCharacters(in: .whitespacesAndNewlines)),
              let scheme = parts.scheme?.lowercased(), scheme == "http" || scheme == "https",
              let host = parts.host else { return false }
        return allows(host: host)
    }

    static func allows(host raw: String) -> Bool {
        var host = raw.lowercased()
        if host.hasPrefix("["), host.hasSuffix("]") { host = String(host.dropFirst().dropLast()) }
        if host.hasSuffix(".") { host.removeLast() }
        guard !host.isEmpty else { return false }
        if let bytes = address(host) {
            return ranges.contains { range in address(range.network).map { matches(bytes, $0, prefix: range.prefix) } ?? false }
        }
        return names.contains(host) || suffixes.contains { host.hasSuffix($0) && host.count > $0.count }
    }

    /// An IP address as 4 or 16 bytes; an IPv4-mapped IPv6 address (::ffff:a.b.c.d) as its IPv4 address.
    static func address(_ text: String) -> [UInt8]? {
        var v4 = in_addr()
        if inet_pton(AF_INET, text, &v4) == 1 { return withUnsafeBytes(of: &v4) { Array($0) } }
        var v6 = in6_addr()
        guard inet_pton(AF_INET6, text, &v6) == 1 else { return nil }
        let bytes = withUnsafeBytes(of: &v6) { Array($0) }
        if bytes[0..<10].allSatisfy({ $0 == 0 }), bytes[10] == 0xff, bytes[11] == 0xff { return Array(bytes[12...]) }
        return bytes
    }

    private static func matches(_ a: [UInt8], _ network: [UInt8], prefix: Int) -> Bool {
        guard a.count == network.count else { return false }
        for bit in 0..<prefix {
            let mask = UInt8(0x80) >> UInt8(bit % 8)
            if a[bit / 8] & mask != network[bit / 8] & mask { return false }
        }
        return true
    }

    /// Why an address is refused, for Settings and the server's start.
    static func refusal(_ address: String) -> String {
        "\(address) isn't on this Mac or your own network. The model server must be on this Mac, your local network, or your tailnet (an address such as 127.0.0.1, 192.168.x.x, 10.x.x.x, 100.x.x.x, a .local or .ts.net name). A cloud model is set apart, under Cloud model."
    }
}
