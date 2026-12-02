import Darwin
import Foundation

/// Who listens on the model server's port on this Mac. Ollo sends meetings to the model server, so with a model
/// on this Mac (LM Studio's 1234, Ollama's 11434) whatever listens there must run as this user: another user's
/// process on that port would get every transcript. Checked before the server starts. Nothing listening yet is
/// fine (LM Studio not started); the server can't see other users' processes, so this check is the app's.
enum ModelPort {
    enum Owner: Equatable { case nobody, me, someoneElse }

    struct Failure: LocalizedError {
        let message: String
        var errorDescription: String? { message }
    }

    /// Whether something listens on `port` on this Mac, and whether one of this user's processes does.
    static func owner(port: UInt16) -> Owner {
        decide(listening: listening(port), mine: listensAsMe(port))
    }

    /// Something listening that none of this user's processes holds belongs to someone else.
    static func decide(listening: Bool, mine: Bool) -> Owner {
        mine ? .me : listening ? .someoneElse : .nobody
    }

    /// Refuses a model address on this Mac whose port another user holds. Other addresses aren't checked here.
    static func check(_ address: String) throws {
        guard let parts = URLComponents(string: address), let host = parts.host?.lowercased().trimmingCharacters(in: CharacterSet(charactersIn: "[]")),
              host == "localhost" || PrivateNetwork.address(host).map(isLoopback) == true else { return }
        let port = UInt16(parts.port ?? (parts.scheme?.lowercased() == "https" ? 443 : 80))
        guard owner(port: port) == .someoneElse else { return }
        throw Failure(message: "Another user on this Mac runs what listens on port \(port), where your model server should be, so Ollo won't send it your meetings. Quit it, or start your model server on another port and set that address in Settings → AI Models.")
    }

    private static func isLoopback(_ bytes: [UInt8]) -> Bool {
        bytes.count == 4 ? bytes[0] == 127 : bytes == [UInt8](repeating: 0, count: 15) + [1]
    }

    /// Whether a TCP connection to the port on 127.0.0.1 or ::1 is accepted.
    static func listening(_ port: UInt16) -> Bool {
        connects(family: AF_INET, port: port) || connects(family: AF_INET6, port: port)
    }

    private static func connects(family: Int32, port: UInt16) -> Bool {
        let fd = socket(family, SOCK_STREAM, 0)
        guard fd >= 0 else { return false }
        defer { close(fd) }
        if family == AF_INET {
            var addr = sockaddr_in()
            addr.sin_family = sa_family_t(AF_INET)
            addr.sin_port = port.bigEndian
            addr.sin_addr.s_addr = inet_addr("127.0.0.1")
            return withUnsafePointer(to: &addr) {
                $0.withMemoryRebound(to: sockaddr.self, capacity: 1) { connect(fd, $0, socklen_t(MemoryLayout<sockaddr_in>.size)) == 0 }
            }
        }
        var addr = sockaddr_in6()
        addr.sin6_family = sa_family_t(AF_INET6)
        addr.sin6_port = port.bigEndian
        addr.sin6_addr = in6addr_loopback
        return withUnsafePointer(to: &addr) {
            $0.withMemoryRebound(to: sockaddr.self, capacity: 1) { connect(fd, $0, socklen_t(MemoryLayout<sockaddr_in6>.size)) == 0 }
        }
    }

    /// Whether one of this user's processes has a TCP socket listening on the port (libproc: each process's
    /// sockets; other users' processes can't be read, which is why "someone else" is what remains).
    static func listensAsMe(_ port: UInt16) -> Bool {
        let me = getuid()
        let count = proc_listpids(UInt32(PROC_UID_ONLY), me, nil, 0)
        guard count > 0 else { return false }
        var pids = [pid_t](repeating: 0, count: Int(count) / MemoryLayout<pid_t>.size + 16)
        let size = proc_listpids(UInt32(PROC_UID_ONLY), me, &pids, Int32(pids.count * MemoryLayout<pid_t>.size))
        for pid in pids.prefix(Int(size) / MemoryLayout<pid_t>.size) where pid > 0 {
            if owner(of: pid) == me, listens(pid, on: port) { return true }
        }
        return false
    }

    private static func owner(of pid: pid_t) -> uid_t? {
        var info = proc_bsdinfo()
        let size = Int32(MemoryLayout<proc_bsdinfo>.size)
        return proc_pidinfo(pid, PROC_PIDTBSDINFO, 0, &info, size) == size ? info.pbi_uid : nil
    }

    private static func listens(_ pid: pid_t, on port: UInt16) -> Bool {
        let bytes = proc_pidinfo(pid, PROC_PIDLISTFDS, 0, nil, 0)
        guard bytes > 0 else { return false }
        var fds = [proc_fdinfo](repeating: proc_fdinfo(), count: Int(bytes) / MemoryLayout<proc_fdinfo>.size + 8)
        let got = proc_pidinfo(pid, PROC_PIDLISTFDS, 0, &fds, Int32(fds.count * MemoryLayout<proc_fdinfo>.size))
        guard got > 0 else { return false }
        for fd in fds.prefix(Int(got) / MemoryLayout<proc_fdinfo>.size) where fd.proc_fdtype == PROX_FDTYPE_SOCKET {
            var info = socket_fdinfo()
            let size = Int32(MemoryLayout<socket_fdinfo>.size)
            guard proc_pidfdinfo(pid, fd.proc_fd, PROC_PIDFDSOCKETINFO, &info, size) == size,
                  info.psi.soi_kind == SOCKINFO_TCP else { continue }
            let tcp = info.psi.soi_proto.pri_tcp
            // The socket's own stat carries no owner (its uid reads 0): the process's (owner(of:)) is the one.
            if tcp.tcpsi_state == TSI_S_LISTEN, UInt16(bigEndian: UInt16(truncatingIfNeeded: tcp.tcpsi_ini.insi_lport)) == port { return true }
        }
        return false
    }
}
