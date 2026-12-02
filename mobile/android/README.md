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

## Layout

| File | |
|---|---|
| `PhoneCrypto.kt` | HKDF-SHA256 and AES-256-GCM (javax.crypto only) |
| `Pairing.kt` | the pairing link; `PairingStore` keeps the secret sealed with an Android Keystore key |
| `Snapshot.kt` | the usage snapshot (org.json) |
| `Sync.kt` | fetching over the local network, the saved snapshot, WorkManager every 15 minutes |
| `MainActivity.kt` | the pairing and usage screens; `PairLinkActivity` receives `sentripet://pair` links |
| `Theme.kt` | colours (light and dark), text sizes and the `Ring` of the quota left |
| `MainAis.kt` | the four main AIs shown at the top and in the widget (chosen in the app, or the first four with a number) |
| `UsageWidget.kt` | the home-screen widget (Glance): rings drawn as pictures, laid out by `WidgetGrid` for the widget's size |
| `Fmt.kt` | times, durations and window names in the phone's language |

Texts are in `app/src/main/res/values*/strings.xml` (English, Traditional and Simplified Chinese, Japanese, Korean);
keep the keys and placeholders the same in every file.
