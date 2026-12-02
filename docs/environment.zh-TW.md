# 開發與測試環境

[English](environment.md) | **繁體中文**

SentriPet 是在這台電腦上開發與測試的。README 與版本說明裡的 CPU 數字（例如 [#8](https://github.com/daven55663/SentriPet-AI/issues/8) 的量測）
都是在這裡用 `SentriPet --dev --perf-test` 量的；較慢的 CPU 數字會高一些，但版本之間的差異相近。

最後更新：2026-12-02（SentriPet 2.8.0；3.0 手機 App 開發中）

## 硬體

| | |
|---|---|
| CPU | Intel Core Ultra 7 265KF（20 核／20 執行緒） |
| 記憶體 | 64 GB |
| 顯示卡 | NVIDIA GeForce RTX 5070 Ti（SentriPet 預設用 CPU 繪製，不使用顯示卡） |
| 螢幕 | 3 台 1920×1080，縮放 100% |

## 軟體

| | |
|---|---|
| 作業系統 | Windows 11 專業版 25H2（組建 26300.9974） |
| .NET | SDK 10.0.401（執行階段 10.0.12） |
| 介面框架 | Avalonia 12.1.3（Skia、HarfBuzz、Fluent 主題） |
| 工具 | Git 2.55、GitHub CLI 2.101、Python 3.12（翻譯腳本） |
| AI 工具（也是 SentriPet 讀取用量的來源） | Claude 桌面版 6.28899.6.0（Claude Code 2.1.333）、Codex 26.1120（執行環境 26.1130、codex CLI 0.167）、agy 1.5.21 |
| Android App（3.0，開發中） | Android Studio 2026.2.2（JetBrains Runtime 25.0.4）、Gradle 9.6.0、Android Gradle Plugin 9.5.3、Kotlin 2.4.21、Jetpack Compose 1.12、Glance 1.2；在 Android Emulator 37.3 的 Android 17（API 37）映像檔上試用 |
| iOS App（3.0，開發中） | 以 SwiftUI 與 WidgetKit 撰寫，支援 iOS 17 以上；在 GitHub 的 Mac（macOS 26、Xcode 26.6、XcodeGen 2.48.0）上建置，並在 iPhone 17 Pro 模擬器（iOS 26.5）上試用——這裡沒有 Mac 與 iPhone |
| 加密中繼（3.0，在外面也能看） | Cloudflare Worker 與 Durable Objects，純 JavaScript；在這台電腦以 Node 26.13、在 GitHub 的 Linux 上以 Node 測試，並以 Wrangler 4.170.0 在 Cloudflare 自己的執行環境中試跑（`wrangler dev`，尚未部署）；Android App 的通知使用 Firebase Cloud Messaging 26.0.2 |
| 開發方式 | 使用 Claude Code（Claude Opus 5.5）開發 |

## 自動測試

| | |
|---|---|
| 這台電腦 | 核心測試（1144 項）、桌寵自我測試（166 項）、實機煙霧測試——每次推送前都跑；Android App 另跑單元測試，並在模擬器上連桌面版的手機服務實測；「在外面也能看」另跑中繼的測試與經過本機中繼的端對端測試 |
| GitHub Actions | 在 Windows Server 2025、macOS 26（Apple 晶片）、Ubuntu 24.04（虛擬螢幕）上跑同樣的測試並打包四個安裝檔，也跑中繼的測試與「在外面也能看」的端對端測試（Ubuntu）、Android App 的單元測試並在 Ubuntu 上建置除錯版，以及 iOS App 的單元測試、模擬器建置與在 iPhone 模擬器上連桌面版手機服務與本機中繼的實測（macOS）；發佈前每個安裝檔都先跑自我測試，發佈後再用 Scoop、Homebrew、winget 實際安裝測一次 |

macOS 與 Linux 版通過了這些自動測試，但還沒有在實體 Mac 或 Linux 電腦上長時間使用；
遇到問題歡迎[開 issue](https://github.com/daven55663/SentriPet-AI/issues/new)。
