# SentriPet for Android (3.0, in development)

The phone app of SentriPet: it pairs with the desktop app through a QR code, fetches the encrypted usage snapshot over
the local network and shows it in the app and in a home-screen widget, as rings of the quota left (styled after iOS,
light and dark). Plan and roadmap:
[docs/plan-3.0-mobile.md](../../docs/plan-3.0-mobile.md), [#47](https://github.com/daven55663/SentriPet-AI/issues/47);
this phase is [#49](https://github.com/daven55663/SentriPet-AI/issues/49). The format is described in
[docs/phone-sync.md](../../docs/phone-sync.md).

## Build

Requirements: JDK 17 or newer (Android Studio's bundled `jbr` works) and the Android SDK with platform 37
(`ANDROID_HOME`, or `sdk.dir` in `local.properties`, which Android Studio writes and git ignores).

```sh
cd mobile/android
./gradlew :app:testDebugUnitTest :app:assembleDebug
```

The APK is `app/build/outputs/apk/debug/app-debug.apk`. The unit tests read `../shared/test-vectors.json`, the same
file the desktop's core tests and `node mobile/shared/check-vectors.mjs` check, so the three implementations must agree.
CI runs both tasks on Ubuntu and keeps the APK as an artifact.

## Try it without a phone

1. Start a stand-in desktop with sample data (a real `PhoneSync` and `PhoneServer`; the pairing link it prints uses
   10.0.2.2, the emulator's address of the host; the last argument picks the sample set — a, b, c or mix, five AIs):

   ```sh
   xplat/SentriPet.Tests/bin/Release/net10.0/SentriPet.Tests.exe --phone-demo 47292 1800 10.0.2.2 mix
   ```

2. Start an emulator, install the APK and open the link:

   ```sh
   adb install -r app/build/outputs/apk/debug/app-debug.apk
   adb shell am start -a android.intent.action.VIEW -d '<the printed link>'
   ```

`node mobile/shared/check-vectors.mjs --fetch '<link>'` does the same as the app from the command line.

## Away from home

When *away from home* is on at the computer, the snapshot the phone gets on the same Wi-Fi carries a remote pass
(docs/phone-sync.md). The app keeps it sealed with its Keystore key, renews it for 14 days with every fetch on the
computer's Wi-Fi, and reads the relay's sealed copy on mobile data or when the computer does not answer. To try it on
the emulator with a relay on this computer (`adb reverse` makes the computer's 127.0.0.1:8787 the emulator's too):

```sh
node relay/dev.mjs
adb reverse tcp:8787 tcp:8787
xplat/SentriPet.Tests/bin/Release/net10.0/SentriPet.Tests.exe --phone-demo 47292 1800 10.0.2.2 mix --relay http://127.0.0.1:8787
```

Pair with the printed link, then stop the demo: the app's title line says *via the relay*.

Notifications from the computer come through Firebase Cloud Messaging and need a Firebase project: put its four
values into `~/.gradle/gradle.properties` (or the `SENTRIPET_FCM_*` environment variables) before building —
`sentripet.fcm.appId`, `sentripet.fcm.apiKey`, `sentripet.fcm.projectId`, `sentripet.fcm.senderId` — and the
project's service account on the relay (relay/README.md). Without them the app never starts Firebase; the switch then
only gives the reminder two days before the pass ends.

## Layout

| File | |
|---|---|
| `PhoneCrypto.kt` | HKDF-SHA256 and AES-256-GCM (javax.crypto only) |
| `Pairing.kt` | the pairing link; `PairingStore` keeps the secret sealed with an Android Keystore key |
| `Snapshot.kt` | the usage snapshot (org.json) |
| `Sync.kt` | fetching over the local network (or through the relay), the saved snapshot, WorkManager every 15 minutes |
| `Remote.kt` | away from home: the relay's address, the remote pass (sealed like the pairing secret) and the relay's requests |
| `Push.kt` | Firebase Cloud Messaging (only in builds with a Firebase project): the registration with the relay, the incoming messages |
| `Notifier.kt` | the phone's notifications: an AI finished or waits (opened with the relay key), and the reminder before the pass ends |
| `MainActivity.kt` | the pairing and usage screens; `PairLinkActivity` receives `sentripet://pair` links |
| `Theme.kt` | colours (light and dark), text sizes and the `Ring` of the quota left |
| `MainAis.kt` | the four main AIs shown at the top and in the widget (chosen in the app, or the first four with a number) |
| `UsageWidget.kt` | the home-screen widget (Glance): rings drawn as pictures, laid out by `WidgetGrid` for the widget's size |
| `Fmt.kt` | times, durations and window names in the phone's language |

Texts are in `app/src/main/res/values*/strings.xml` (English, Traditional and Simplified Chinese, Japanese, Korean);
keep the keys and placeholders the same in every file.
