import SentriPetKit
import UIKit
import UserNotifications

/// The notifications the app arranges itself: the reminder two days before the remote pass ends (a local notification
/// set for that moment, moved whenever the pass is renewed) and this iPhone's registration with the relay for the
/// computer's "done / waiting" notifications.
@MainActor
enum Notices {
    static let reminderId = "away-ending"
    private static var registeredThisLaunch = false

    /// The user let SentriPet show notifications (in iOS's settings).
    static func allowed() async -> Bool {
        switch await UNUserNotificationCenter.current().notificationSettings().authorizationStatus {
        case .authorized, .provisional, .ephemeral: return true
        default: return false
        }
    }

    /// The switch was turned on: asks iOS (once; later it answers with what the user chose before).
    static func ask() async -> Bool {
        (try? await UNUserNotificationCenter.current().requestAuthorization(options: [.alert, .sound, .badge])) ?? false
    }

    /// After every refresh and when the switch changes: the reminder for the current expiry, the device token and the
    /// relay's list of this pass's phones.
    static func update() async {
        let store = RemoteStore()
        let center = UNUserNotificationCenter.current()
        let allowed = await allowed()
        if !registeredThisLaunch, store.load()?.valid(Date()) == true {
            // once per launch while there is a pass, before the switch is on too (iOS asks nothing for a token): the
            // token comes to the app delegate, and a build without the push entitlement learns here that it gets none,
            // so the switch says "reminder only" from the start; the token goes to the relay only once the switch is on
            registeredThisLaunch = true
            UIApplication.shared.registerForRemoteNotifications()
        }
        if store.notify && allowed, let remote = store.load(), remote.valid(Date()) {
            if store.remindedFor != remote.expiresAt {
                let content = UNMutableNotificationContent()
                content.title = L("reminder_title")
                content.body = L("reminder_body", Fmt.date(remote.expiresAt))
                content.sound = .default
                let at = remote.expiresAt.addingTimeInterval(-2 * RemoteState.day)
                let trigger = UNTimeIntervalNotificationTrigger(timeInterval: Swift.max(5, at.timeIntervalSinceNow), repeats: false)
                try? await center.add(UNNotificationRequest(identifier: reminderId, content: content, trigger: trigger))
                store.remindedFor = remote.expiresAt
            }
        } else {
            center.removePendingNotificationRequests(withIdentifiers: [reminderId])
            store.remindedFor = nil
        }
        await Push.sync(allowed: allowed)
    }

    /// Unpaired or "away from home" turned off: no reminder for a pass the phone no longer has.
    static func forget() {
        UNUserNotificationCenter.current().removePendingNotificationRequests(withIdentifiers: [reminderId])
    }
}

/// Receives the device token from iOS and shows notifications while the app is open.
final class AppDelegate: NSObject, UIApplicationDelegate, UNUserNotificationCenterDelegate {
    func application(_ application: UIApplication,
                     didFinishLaunchingWithOptions launchOptions: [UIApplication.LaunchOptionsKey: Any]? = nil) -> Bool {
        UNUserNotificationCenter.current().delegate = self
        return true
    }

    func application(_ application: UIApplication, didRegisterForRemoteNotificationsWithDeviceToken deviceToken: Data) {
        let store = RemoteStore()
        store.pushToken = deviceToken.hex
        store.pushUnavailable = false
        Task { await Push.sync(allowed: await Notices.allowed()) }
    }

    func application(_ application: UIApplication, didFailToRegisterForRemoteNotificationsWithError error: Error) {
        // a build without the push entitlement (no paid Apple Developer account): the reminder still works
        let store = RemoteStore()
        store.pushUnavailable = true
    }

    func userNotificationCenter(_ center: UNUserNotificationCenter, willPresent notification: UNNotification,
                                withCompletionHandler completionHandler: @escaping (UNNotificationPresentationOptions) -> Void) {
        completionHandler([.banner, .list, .sound])
    }
}
