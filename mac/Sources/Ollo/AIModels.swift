import AppKit

/// The AI app that writes summaries on "This Mac": LM Studio or Ollama, found on this Mac, and what it has loaded.
/// Everything here talks to the AI app on 127.0.0.1, or opens it; nothing is sent anywhere else.
enum AIApp: String, CaseIterable, Sendable {
    case lmStudio, ollama

    var name: String { self == .lmStudio ? "LM Studio" : "Ollama" }
    var port: Int { self == .lmStudio ? 1234 : 11434 }
    var base: String { "http://127.0.0.1:\(port)/v1" }
    var bundleID: String { self == .lmStudio ? "ai.elementlabs.lmstudio" : "com.electron.ollama" }
    var download: URL { URL(string: self == .lmStudio ? "https://lmstudio.ai" : "https://ollama.com/download")! }

    /// The app on disk, if it is installed.
    @MainActor var installedAt: URL? {
        NSWorkspace.shared.urlForApplication(withBundleIdentifier: bundleID)
            ?? ["/Applications/\(self == .lmStudio ? "LM Studio" : "Ollama").app"].map(URL.init(fileURLWithPath:))
                .first { FileManager.default.fileExists(atPath: $0.path) }
    }

    static func from(base: String?) -> AIApp? {
        guard let base, let port = URL(string: base)?.port else { return nil }
        return allCases.first { $0.port == port }
    }
}

struct AIModel: Sendable, Equatable {
    let id: String
    let embedding: Bool
    /// Loaded in memory now (nil: the app doesn't say).
    let loaded: Bool?
    /// How much it can read at once, in tokens, as loaded (nil: not known).
    let context: Int?
    /// Its size on disk, about what it takes in memory loaded (nil: not known).
    var bytes: Int64? = nil

    var sizeText: String? { bytes.map { ByteCountFormatter.string(fromByteCount: $0, countStyle: .memory) } }
}

/// What the AI app at one address says: nil models when it doesn't answer.
struct AIStatus: Sendable {
    let base: String
    let models: [AIModel]?
    var answering: Bool { models != nil }
    var chat: [AIModel] { models?.filter { !$0.embedding } ?? [] }
    var embeddings: [AIModel] { models?.filter(\.embedding) ?? [] }
}

enum AIModels {
    /// The model Ollo is tuned for. LM Studio lists it as "qwen/qwen3.6-35b-a3b".
    static let preferred = "qwen3.6-35b-a3b"
    /// Room a long meeting needs, in tokens: summaries send it in parts of about this size.
    static let neededContext = 32768

    static func isPreferred(_ id: String) -> Bool { id == preferred || id.hasSuffix("/" + preferred) }

    /// A model to suggest for this Mac's memory, with its size, for someone who has none yet.
    static var suggestion: (name: String, why: String) {
        let gb = Int(ProcessInfo.processInfo.physicalMemory / 1_073_741_824)
        if gb >= 32 { return ("Qwen3.6 35B A3B", "the model Ollo is tuned for (about 20 GB; this Mac has \(gb) GB of memory)") }
        if gb >= 16 { return ("Qwen3 8B", "a smaller model that fits this Mac's \(gb) GB of memory (about 5 GB)") }
        return ("Qwen3 4B", "a small model for this Mac's \(gb) GB of memory (about 3 GB); summaries will be simpler")
    }

    /// Asks the AI app at `base` what it has. LM Studio's own API says which models are loaded and with how much room;
    /// Ollama's says which are running; anything else is asked the standard /models.
    static func status(_ base: String) async -> AIStatus {
        let root = base.hasSuffix("/v1") ? String(base.dropLast(3)) : base
        if let json = await get(root + "/api/v0/models"), let data = json["data"] as? [[String: Any]] {
            let models = data.compactMap { m -> AIModel? in
                guard let id = m["id"] as? String else { return nil }
                return AIModel(id: id, embedding: (m["type"] as? String) == "embeddings",
                               loaded: (m["state"] as? String).map { $0 == "loaded" },
                               context: m["loaded_context_length"] as? Int, bytes: (m["size_bytes"] as? NSNumber)?.int64Value)
            }
            return AIStatus(base: base, models: models)
        }
        if let tags = await get(root + "/api/tags"), let list = tags["models"] as? [[String: Any]] {
            let running = (await get(root + "/api/ps"))?["models"] as? [[String: Any]] ?? []
            let models = list.compactMap { m -> AIModel? in
                guard let id = m["name"] as? String else { return nil }
                let run = running.first { ($0["name"] as? String) == id }
                return AIModel(id: id, embedding: id.lowercased().contains("embed"), loaded: run != nil,
                               context: run?["context_length"] as? Int)
            }
            return AIStatus(base: base, models: models)
        }
        if let json = await get(base + "/models"), let data = json["data"] as? [[String: Any]] {
            let models = data.compactMap { $0["id"] as? String }.map {
                AIModel(id: $0, embedding: $0.lowercased().contains("embed"), loaded: nil, context: nil)
            }
            return AIStatus(base: base, models: models)
        }
        return AIStatus(base: base, models: nil)
    }

    /// The best chat model in a list: the preferred one, else one that is loaded, else the first.
    static func pick(_ chat: [AIModel]) -> AIModel? {
        chat.first { isPreferred($0.id) } ?? chat.first { $0.loaded == true } ?? chat.first
    }

    /// On first start, while Settings names no AI app and no model: LM Studio or Ollama, whichever answers, and the
    /// models it has. What it finds is saved in Settings.
    static func findIfUnset() async {
        guard Config.modelURL == nil, Config.model == nil else { return }
        for app in AIApp.allCases {
            let found = await status(app.base)
            guard let pick = pick(found.chat) else { continue }
            Config.modelURL = app.base
            Config.model = pick.id
            if Config.embeddingModel == nil, let embed = found.embeddings.first { Config.embeddingModel = embed.id }
            return
        }
    }

    /// How much transcript goes to the model in one call (Ollo:SummaryPartChars), for a model loaded with room for
    /// `context` tokens: about 3 characters a token, after room for the instructions and the answer.
    static func partChars(context: Int) -> Int {
        min(140_000, max(6_000, (context - 6_000) * 3))
    }

    // MARK: LM Studio's command line (lms), for starting its server and loading a model with enough room

    static var lms: URL? {
        let path = FileManager.default.homeDirectoryForCurrentUser.appendingPathComponent(".lmstudio/bin/lms")
        return FileManager.default.isExecutableFile(atPath: path.path) ? path : nil
    }

    /// Runs `lms` with these arguments; the text it printed, and whether it succeeded.
    static func runLMS(_ args: [String]) async -> (ok: Bool, output: String) {
        guard let lms else { return (false, "LM Studio's command line (lms) isn't installed. Open LM Studio once to set it up.") }
        return await Task.detached {
            let p = Process()
            p.executableURL = lms
            p.arguments = args
            let out = Pipe()
            p.standardOutput = out
            p.standardError = out
            p.standardInput = FileHandle.nullDevice
            do { try p.run() } catch { return (false, error.localizedDescription) }
            let text = String(decoding: out.fileHandleForReading.readDataToEndOfFile(), as: UTF8.self)
            p.waitUntilExit()
            return (p.terminationStatus == 0, text.trimmingCharacters(in: .whitespacesAndNewlines))
        }.value
    }

    private static func get(_ url: String) async -> [String: Any]? {
        guard let url = URL(string: url) else { return nil }
        var request = URLRequest(url: url)
        request.timeoutInterval = 2
        guard let (data, response) = try? await URLSession.shared.data(for: request),
              (response as? HTTPURLResponse)?.statusCode == 200 else { return nil }
        return try? JSONSerialization.jsonObject(with: data) as? [String: Any]
    }
}
