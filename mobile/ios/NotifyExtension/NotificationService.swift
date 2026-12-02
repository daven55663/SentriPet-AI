import SentriPetKit
import UserNotifications

/// Opens the relay's sealed notification (`sp`) with the remote pass from the shared Keychain and writes its text in
/// the phone's language before iOS shows it. When it cannot (the pass ended, another pass), the plain text the push
/// itself carries stays ("SentriPet: an AI on your computer finished or is waiting").
final class NotificationService: UNNotificationServiceExtension {
    override func didReceive(_ request: UNNotificationRequest,
                             withContentHandler contentHandler: @escaping (UNNotificationContent) -> Void) {
        guard let content = request.content.mutableCopy() as? UNMutableNotificationContent else {
            contentHandler(request.content)
            return
        }
        if let sp = content.userInfo["sp"] as? String, let key = RemoteStore().load()?.keys?.key,
           let notice = RemoteNotice.open(sp, key: key) {
            content.title = Fmt.event(notice.event, name: notice.name)
            var body = L("push_on", PairingStore().name ?? L("your_computer"))
            if let seconds = notice.event.seconds, seconds >= 60 { body = L("push_after", body, Fmt.duration(seconds)) }
            content.body = body
            content.threadIdentifier = notice.event.kind
        }
        contentHandler(content)
    }
}
