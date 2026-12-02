# Development and test environment

**English** | [繁體中文](environment.zh-TW.md)

The machine SentriPet is developed and tested on. The CPU figures in the README and the release notes (for example
the ones in [#8](https://github.com/daven55663/SentriPet-AI/issues/8)) were measured here with `SentriPet --dev --perf-test`;
on a slower CPU the numbers are higher, the differences between versions similar.

Last updated: 2026-12-02 (SentriPet 2.8.0; the 3.0 phone app in development)

## Hardware

| | |
|---|---|
| CPU | Intel Core Ultra 7 265KF (20 cores / 20 threads) |
| Memory | 64 GB |
| Graphics | NVIDIA GeForce RTX 5070 Ti (SentriPet draws on the CPU by default and does not use it) |
| Screens | 3 × 1920×1080, scaling 100% |

## Software

| | |
|---|---|
| Operating system | Windows 11 Pro 25H2 (build 26300.9974) |
| .NET | SDK 10.0.401 (runtime 10.0.12) |
| UI framework | Avalonia 12.1.3 (Skia, HarfBuzz; Fluent theme) |
| Tools | Git 2.55, GitHub CLI 2.101, Python 3.12 (translation scripts) |
| AI tools (also the usage sources SentriPet reads) | Claude desktop app 6.28899.6.0 (Claude Code 2.1.333), Codex 26.1120 (runtime 26.1130, codex CLI 0.167), agy 1.5.21 |
| Android app (3.0, in development) | Android Studio 2026.2.2 (JetBrains Runtime 25.0.4), Gradle 9.6.0, Android Gradle Plugin 9.5.3, Kotlin 2.4.21, Jetpack Compose 1.12, Glance 1.2; tried on the Android Emulator 37.3 with an Android 17 (API 37) image |
| iOS app (3.0, in development) | SwiftUI and WidgetKit for iOS 17 and later; built and tried on GitHub's Macs (macOS 26, Xcode 26.6, XcodeGen 2.48.0) on the iPhone 17 Pro simulator (iOS 26.5) — there is no Mac or iPhone here |
| Encrypted relay (3.0, away from home) | A Cloudflare Worker with Durable Objects in plain JavaScript; tested with Node 26.13 here and Node on GitHub's Linux, and in Cloudflare's own runtime with Wrangler 4.170.0 (`wrangler dev`, not deployed yet); the Android app's notifications use Firebase Cloud Messaging 26.0.2 |
| Development | With Claude Code (Claude Opus 5.5) |

## Automated tests

| | |
|---|---|
| This machine | Core checks (1144), the app's self-test (166), a smoke test of the real app — before every push; for the Android app its unit tests and a run on the emulator against the desktop's phone server; for away from home the relay's tests and an end-to-end run through a local relay |
| GitHub Actions | The same on Windows Server 2025, macOS 26 (Apple silicon) and Ubuntu 24.04 (a virtual display), plus the four packages, the relay's tests and the away-from-home end-to-end run (Ubuntu), the Android app (its unit tests and a debug build on Ubuntu) and the iOS app (its unit tests, a simulator build and a run on the iPhone simulator against the desktop's phone server and the local relay, on macOS); each package runs its own self-test before a release is published, and SentriPet is installed through Scoop, Homebrew and winget and tested again |

The macOS and Linux versions pass these automated tests but have not been used for long on real Macs or Linux PCs yet —
please [open an issue](https://github.com/daven55663/SentriPet-AI/issues/new) if something looks wrong there.
