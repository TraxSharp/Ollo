import AppKit
import UserNotifications

/// Settings → Calendar → "Remind me to record": a notification about a minute before an event with other people,
/// "Design review starts at 2:00 PM. Record?". Its Record button brings the window up and starts recording through
/// the page, as the Record shortcut does (so the notice about recording a call still comes first, once); nothing
/// records without that press. Checked every 15 seconds while Ollo runs; nothing is scheduled ahead.
@MainActor
final class RecordReminder: NSObject, UNUserNotificationCenterDelegate {
    nonisolated static let category = "net.traxsharp.ollo.calendar"
    nonisolated static let recordAction = "record"

    /// Record was pressed on a reminder.
    var onRecord: (() -> Void)?
    /// The reminder itself was clicked: the window comes up, nothing more.
    var onOpen: (() -> Void)?

    private let calendar: MeetingCalendar
    private var timer: Timer?
    private var reminded: [String: Date] = [:]

    init(calendar: MeetingCalendar) {
        self.calendar = calendar
    }

    /// Notifications need a real app bundle: `swift run` and the tests have none, and the center throws without one.
    /// Nonisolated, so requestPermission can ask for it off the main actor: a center the main actor held and then
    /// sent to the nonisolated requestAuthorization is refused as a possible data race by Xcode's compiler.
    nonisolated private static var center: UNUserNotificationCenter? {
        Bundle.main.bundleIdentifier == nil || Bundle.main.bundleURL.pathExtension != "app" ? nil : .current()
    }

    /// Starts or stops the checks, to match Settings. Call at launch and after any change in Settings → Calendar.
    func update() {
        guard let center = Self.center else { return }
        center.delegate = self
        let record = UNNotificationAction(identifier: Self.recordAction, title: "Record", options: [.foreground])
        center.setNotificationCategories([UNNotificationCategory(identifier: Self.category, actions: [record], intentIdentifiers: [])])
        let wanted = calendar.on && calendar.remind && calendar.hasEventAccess
        if wanted, timer == nil {
            timer = Timer.scheduledTimer(withTimeInterval: 15, repeats: true) { [weak self] _ in
                MainActor.assumeIsolated { self?.check() }
            }
            timer?.tolerance = 5
            check()
        } else if !wanted {
            timer?.invalidate()
            timer = nil
        }
    }

    /// Asks macOS to allow Ollo's notifications (its prompt, the first time); true if they're allowed.
    nonisolated func requestPermission() async -> Bool {
        guard let center = Self.center else { return false }
        return (try? await center.requestAuthorization(options: [.alert, .sound])) ?? false
    }

    private func check() {
        let now = Date()
        reminded = reminded.filter { $0.value > now.addingTimeInterval(-3600) }
        let events = calendar.events(from: now, to: now.addingTimeInterval(CalendarChoice.reminderLead + 30))
        for event in CalendarChoice.reminders(events, at: now, reminded: Set(reminded.keys)) {
            let key = CalendarChoice.reminderKey(event)
            reminded[key] = event.start
            post(event, key: key)
        }
    }

    static func text(_ event: CalendarEvent) -> String {
        let title = event.title.trimmingCharacters(in: .whitespacesAndNewlines)
        let time = event.start.formatted(date: .omitted, time: .shortened)
        return "\(title.isEmpty ? "A meeting" : title) starts at \(time). Record?"
    }

    private func post(_ event: CalendarEvent, key: String) {
        guard let center = Self.center else { return }
        let content = UNMutableNotificationContent()
        content.body = Self.text(event)
        content.categoryIdentifier = Self.category
        content.sound = .default
        center.add(UNNotificationRequest(identifier: "ollo.calendar.\(key)", content: content, trigger: nil))
    }

    // Shown even while Ollo is in front.
    nonisolated func userNotificationCenter(_ center: UNUserNotificationCenter, willPresent notification: UNNotification) async
        -> UNNotificationPresentationOptions {
        [.banner, .sound]
    }

    nonisolated func userNotificationCenter(_ center: UNUserNotificationCenter, didReceive response: UNNotificationResponse) async {
        let action = response.actionIdentifier
        let ours = response.notification.request.content.categoryIdentifier == Self.category
        guard ours else { return }
        await MainActor.run {
            if action == Self.recordAction { onRecord?() } else if action == UNNotificationDefaultActionIdentifier { onOpen?() }
        }
    }
}
