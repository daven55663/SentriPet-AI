# SentriPet for iPhone (3.0, in development)

The iPhone app of SentriPet: it pairs with the desktop app through a QR code, fetches the encrypted usage snapshot over
the local network and shows the main AIs as rings — in the app, in home-screen widgets (small, medium, large) and in
lock-screen widgets (circular, rectangular, one line). Plan and roadmap:
[docs/plan-3.0-mobile.md](../../docs/plan-3.0-mobile.md), [#47](https://github.com/daven55663/SentriPet-AI/issues/47);
this phase is [#50](https://github.com/daven55663/SentriPet-AI/issues/50). The format is described in
[docs/phone-sync.md](../../docs/phone-sync.md); the Android app is in [../android](../android).

## Build

Requirements: a Mac with Xcode 26 and [XcodeGen](https://github.com/yonaskolb/XcodeGen) (`brew install xcodegen`).
The Xcode project is generated from `project.yml` and is not in git.

```sh
cd mobile/ios
(cd SentriPetKit && swift test)        # the format and the main AIs, against ../shared/test-vectors.json
xcodegen generate
open SentriPet.xcodeproj               # choose your team under Signing & Capabilities to run it on an iPhone
```

A free Apple account can run it on your own iPhone (the app has to be installed again every 7 days). The app and the
widgets share the pairing secret (Keychain) and the numbers through the App Group `group.io.github.daven55663.sentripet`;
with another team, change the bundle identifiers and the App Group in `project.yml` and `Shared/Store.swift`.

## Try it on a simulator

CI does this on GitHub's Macs (job "iOS app"): it builds the app for the simulator, starts the desktop's phone server
with sample numbers on 127.0.0.1, pairs the simulator with it, checks that the app saved the snapshot and takes
screenshots in four languages, light and dark, plus every widget size. On a Mac, after a simulator build into
`mobile/ios/build`:

```sh
bash mobile/ios/ci-simulator.sh        # screenshots in mobile/ios/screenshots
```

Debug builds understand a few launch arguments for this: `-pair <link>`, `-unpair`, `-show-picker`,
`-scroll-details`, `-scroll-away` and `-render-widgets` (draws the widgets into Documents/widgets). The script also
runs a relay on the Mac (`node relay/dev.mjs`): once the app has the remote pass from the "same Wi-Fi", it stops the
desktop and checks that the app read the relay's copy.

## Away from home and notifications

The remote pass from the same-Wi-Fi snapshot stays in the shared Keychain and is renewed for 14 days with every fetch
on the computer's Wi-Fi; only on mobile data, or when the computer does not answer, the app and the widgets read the
relay's sealed copy. The reminder two days before the pass ends is a local notification and works in every build.

The computer's "done / waiting" notifications come through Apple's push service, which needs the push entitlement and
therefore a paid Apple Developer account: add `aps-environment: development` to the app's entitlements in
`project.yml` (or Signing & Capabilities → + Push Notifications) and put an APNs key on the relay (relay/README.md).
The notification service extension (`NotifyExtension/`) opens the sealed text with the pass and writes it in the
phone's language. Without the entitlement iOS gives the app no device token, and the switch only gives the reminder.

## Layout

| Folder / file | |
|---|---|
| `SentriPetKit/` | Swift package: `PhoneCrypto` (CryptoKit HKDF-SHA256 and AES-256-GCM), `Pairing`, `Snapshot`, `MainAis`, `Level`; its tests read the shared test vectors |
| `Shared/` | used by the app and the widgets: the Keychain and App Group storage, fetching, texts, the rings and the pet, the widget views |
| `App/` | the pairing screen (in-app QR scanner, the Camera app or a pasted link), the usage screen, the choice of the main AIs, background refresh |
| `Widget/` | the WidgetKit extension: the timeline (it fetches when the numbers are older than ten minutes) |
| `NotifyExtension/` | the notification service extension: opens the relay's sealed notifications with the remote pass |
| `Shared/Localizable.xcstrings` | texts in English, Traditional and Simplified Chinese, Japanese and Korean, generated from the Android app's `strings.xml` by `make-strings.py` (iOS-only texts are in that script) — run it after changing those |
