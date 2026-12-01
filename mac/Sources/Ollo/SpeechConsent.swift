import Foundation

/// The answer to "Download the speech tools?" (SpeechDownloadQuestion), remembered in the app's defaults. Nil: not
/// asked yet.
enum SpeechConsent: String {
    case granted, declined

    private static let key = "SpeechToolsConsent"

    static func stored(in defaults: UserDefaults = .standard) -> SpeechConsent? {
        defaults.string(forKey: key).flatMap(SpeechConsent.init(rawValue:))
    }

    func store(in defaults: UserDefaults = .standard) {
        defaults.set(rawValue, forKey: Self.key)
    }
}
