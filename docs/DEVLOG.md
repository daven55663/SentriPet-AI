# SentriPet 開發日誌

新的紀錄寫在最上面。每一項工作也會開一個 GitHub issue 追蹤。

---

## 2026-09-27　跨平台：讓 SentriPet 也能在 macOS 和 Linux 上跑

追蹤 issue：[#12](https://github.com/daven55663/SentriPet-AI/issues/12)

### 為什麼

到 1.2.2 為止，SentriPet 只能在 Windows 上執行：畫面用的是 WPF（Windows 專用），
還用到 Windows Forms（螢幕、系統匣）、Win32 API（透明視窗、滑鼠穿透、全螢幕偵測）、
登錄檔（開機啟動），編譯也靠 Windows 內建的 C# 編譯器。
Claude Code、Codex 在 macOS 和 Linux 上一樣很多人用，希望桌寵也能跟過去。

### 盤點：哪些地方綁死 Windows

| 部分 | 行數 | Windows 專用的東西 | 跨平台難度 |
|---|---|---|---|
| 核心（用量模型、JSON、設定、提醒判斷、背景更新） | 約 1,300 | 顏色型別借用 WPF 的 `Color`；路徑用 `%APPDATA%`；PATH 搜尋用 `;` 和 PATHEXT | 低：換成自己的顏色型別、依作業系統決定路徑 |
| 資料來源（Claude、Codex、Copilot、Ollama、外掛） | 約 2,200 | 各程式的資料夾位置、`cmd.exe`、`taskkill` | 中：每個系統的資料位置不同，部分要實機確認 |
| 畫面（8 種造型、詳情卡、泡泡、設定頁、選單） | 約 6,700 | 全部是 WPF | 高：要換成跨平台框架重寫這一層 |
| 系統整合（系統匣、開機啟動、透明置頂、滑鼠穿透、全螢幕偵測） | 約 400 | Windows Forms、Win32、登錄檔 | 高：三個系統各寫一套 |
| 自動測試 | 約 1,600 | UI 測試用 WPF；外掛測試用 `.cmd` | 核心部分可以直接沿用 |

### 決定：用 Avalonia 重寫畫面層，核心程式碼共用

考慮過的做法：

| 做法 | 優點 | 缺點 |
|---|---|---|
| **Avalonia（.NET 10，C#）** ✅ | 核心、資料來源、300 項測試大多直接沿用；語法和 WPF 很像，造型好移植；支援透明視窗、置頂、系統匣、多螢幕 | 需要安裝 .NET 10 SDK；發佈檔比現在大 |
| Electron | 畫面用網頁技術，最好改 | 全部改寫成 JavaScript；記憶體約 200 MB（之前已決定不要） |
| Tauri | 很輕 | 全部改寫（Rust + 網頁），工具鏈最複雜 |
| .NET MAUI | 微軟官方 | 不支援 Linux |

版本：Avalonia 12.1、.NET 10（長期支援版，支援到 2028 年 11 月）。
使用者同意在開發機安裝 .NET 10 SDK（winget）與從 NuGet 下載 Avalonia 套件。

### 程式碼怎麼放

```
src/                  現在的 Windows 版（WPF，build.cmd 編譯），新版完成前繼續使用
  Core/ Providers/    ← 兩個版本共用的核心：不能用任何 Windows 專用的東西，維持 C# 5 語法
xplat/                新的跨平台版（.NET 10）
  SentriPet.Core/     直接連結 src/Core、src/Providers 的原始碼（同一份檔案，兩邊一起編譯）
  SentriPet.Tests/    核心測試的跨平台版本，在 Windows、macOS、Linux 上跑同一套檢查
  SentriPet.Desktop/  Avalonia 桌寵（第 3 階段開始）
```

### 分階段計畫

- [x] **第 1 階段：核心去 Windows 化**
  顏色改用自己的型別；新增作業系統判斷；設定與記錄檔依系統放在 `%APPDATA%`（Windows）、
  `~/Library/Application Support`（macOS）、`~/.config`（Linux）；PATH 搜尋、萬用字元路徑、
  執行外部指令、結束 codex 程序改成跨平台寫法；各資料來源加上 macOS／Linux 的資料位置。
  Windows 版照常編譯，300 多項測試全部通過。
- [x] **第 2 階段：跨平台核心專案＋三系統 CI**
  建立 `xplat/SentriPet.Core`、`xplat/SentriPet.Tests`；GitHub CI 在 Windows、macOS、Linux
  三台機器上跑核心測試。
- [x] **第 3 階段：Avalonia 桌寵骨架**
  透明、置頂、可拖曳到任何螢幕的視窗；系統匣圖示與右鍵選單；懸停詳情卡；
  先移植果凍桌寵造型；無頭（headless）截圖讓 CI 在三個系統上都畫得出畫面。
- [x] **第 4 階段：移植其餘 7 種造型、設定頁、泡泡**
- [x] **第 5 階段：各系統整合**
  開機啟動（Windows 登錄檔／macOS LaunchAgent／Linux `~/.config/autostart`）、
  通知、只允許一個執行中的程式、滑鼠穿透、全螢幕時躲起來。
- [x] **第 6 階段：打包發佈**（[v1.4.0](https://github.com/daven55663/SentriPet-AI/releases/tag/v1.4.0)）
  Windows zip、macOS `.app`、Linux tar.gz／AppImage，放上 GitHub Releases（發佈前先跟使用者確認）。
- [x] **第 7 階段：切換**（2.0.0）
  新版在 Windows 上功能追平後改成預設，WPF 版退役。

### 已知風險與待確認

- **Linux 上的 Claude**：Claude 桌面版沒有官方 Linux 版，讀不到桌面版的用量紀錄。
  需要改用 Claude Code 狀態列帶出的官方數字（#9），否則只能顯示推算值。
- **macOS 上各程式的資料位置**：Claude 桌面版（`~/Library/Application Support/Claude`）、
  Copilot CLI 快取、Codex 桌面版的位置是依慣例推測，需要有 Mac 的人實機確認。
- **Linux 透明視窗**：需要有合成器（大部分桌面環境都有）；滑鼠穿透在 X11／Wayland 上做法不同，可能延後。
- **macOS 未簽章**：沒有 Apple 開發者簽章的 `.app` 第一次開啟會被 Gatekeeper 擋，要在說明裡教使用者怎麼開。
- **沒有 Mac、Linux 實機**：開發機是 Windows，macOS／Linux 靠 CI 自動測試與無頭截圖驗證；
  實際桌面行為（拖曳、系統匣、開機啟動）要請有這些系統的人試用回報。

### 進度紀錄

- 2026-09-27：完成盤點與架構決定；安裝 .NET 10 SDK；開始第 1 階段。
- 2026-09-27：**第 1 階段完成**。
  - 新增不依賴任何畫面框架的顏色型別 `Rgba`、作業系統判斷 `Os`、`AppInfo`；WPF 的 `Palette` 移到畫面層。
  - 設定與記錄檔位置：Windows `%APPDATA%\SentriPet`、macOS `~/Library/Application Support/SentriPet`、Linux `~/.config/SentriPet`。
    外掛裡的 `%APPDATA%`、`%LOCALAPPDATA%`、`%USERPROFILE%` 在 macOS／Linux 會對應到相同用途的資料夾。
  - 萬用字元路徑、PATH 搜尋、執行外部指令（macOS／Linux 走 `/bin/sh`，.NET 10 用精確參數清單）、結束 codex 程序都改成跨平台。
  - 各資料來源加上 macOS／Linux 位置：Claude 桌面版（各系統的設定資料夾）、Codex 桌面版（`/Applications/Codex.app`）與 VS Code 擴充裡對應系統的執行檔、Copilot CLI 快取、Ollama。
  - `Lines`（桌寵說的話）與模擬資料 `MockData` 移到核心，兩個版本共用。
  - 新增顏色與作業系統相關測試：Windows 版自我測試 305 → 327 項，全部通過。
- 2026-09-27：**第 2 階段完成（本機）**。建立 `SentriPet.slnx`、`xplat/SentriPet.Core`、`xplat/SentriPet.Tests`（.NET 10），
  核心原始碼直接連結、第一次編譯就過；287 項核心測試在 .NET 10（Windows）全部通過。CI 加入 Windows／macOS／Linux 三系統核心測試。
- 2026-09-27：**第 2 階段完成**。CI 結果：核心測試 macOS 287/287、Linux 287/287、Windows 287/287，
  整個資料層（Claude 推算、Codex 協定、Copilot、Ollama、外掛）在三個系統上都確認正確。
- 2026-09-27：**第 3 階段進行中：Avalonia 桌寵骨架**（`xplat/SentriPet.Desktop`，執行檔名 `SentriPet`）。
  - 查了 Avalonia 12 的重大變更：`SystemDecorations` 改名 `WindowDecorations`；12.0 預覽版的「透明視窗變黑」問題
    只發生在開啟 `ExtendClientAreaToDecorationsHint` 時，而且已修好，桌寵不用那個設定；手動指定 Skia 時要加 `UseHarfBuzz()`。
  - 完成：透明、無邊框、置頂、不出現在工作列的視窗；拖曳移動、靠近螢幕邊緣吸附、記住固定的角落（跨螢幕）；
    點一下互動、右鍵選單（立即更新、大小、移到螢幕、置頂、會說話、快用掉提醒、藏起來、結束）；
    系統匣圖示（顯示／隱藏、立即更新、結束）；用量提醒與「快用掉」提醒沿用核心的判斷。
  - **果凍桌寵造型移植完成**：WPF 與 Avalonia 的 API 很接近，用腳本做機械式轉換（`Visibility` → `IsVisible`、
    變形中心改用 `RenderTransformOrigin` 等）後一次編譯成功；無頭截圖和 WPF 版幾乎一模一樣（著急表情、鬧鐘、閃爍、睡覺、泡泡）。
  - 在 Windows 實際開啟：透明背景、位置、真實用量都正常。
  - `--snapshot 資料夾`：不需要螢幕的無頭截圖；CI 在 Windows／macOS／Linux 都畫一次（Linux 安裝 Noto CJK 字型）。
  - CI 結果：Avalonia 桌寵在 macOS、Linux、Windows 都編譯成功，無頭截圖三個系統都正確（macOS 用蘋方體、Linux 用 Noto CJK）。
- 2026-09-27：**懸停詳情卡移植完成**。卡片放在桌寵外側、箭頭指著被懸停的那隻、蓋在桌寵上面；
  Windows 用系統的全域游標判斷懸停（和 WPF 版一樣，也讓眼睛能跟著整個螢幕上的滑鼠），
  macOS／Linux 用桌寵與卡片視窗自己的滑鼠事件。`--show-detail <id>` 可強制打開卡片測試；CI 截圖也包含詳情卡。
- 2026-09-27：**多國語言（1.3.0）**：繁體中文、简体中文、English、日本語、한국어，兩個版本（WPF、Avalonia）共用。
  - 做法：程式裡的繁中原文就是鍵，`L.T` 翻譯、`L.F` 填入數值（原本用字串串接的句子全部改成完整句型），
    翻譯檔 `src/Lang/*.json` 內嵌在程式裡；缺翻譯時顯示原文。共 359 句。
  - 預設跟隨系統語言；右鍵選單「語言 · Language」與設定頁可以即時切換（重建造型、選單樣式與字型，重新讀取各 AI 的資料）。
  - 字型跟著語言換：Windows 用微軟正黑體／微軟雅黑／Yu Gothic UI／Malgun Gothic／Segoe UI；
    Avalonia 另外列出 macOS（蘋方、Hiragino、Apple SD Gothic Neo）與 Linux（Noto Sans CJK）的字型。
  - 每週重置時間的輸入也看得懂日文（`木曜日`）與韓文（`목요일`）。
  - 新增測試：每一句在每種語言都有翻譯、記號一致、系統語言對應、切換後桌寵說的話與 8 種造型的畫面在英文時沒有中文、
    各語言字型；WPF 自我測試 327 → 402 項，核心測試 287 → 347 項。截圖檢查後把日文、韓文桌寵名牌上的重置時間改短，避免被截斷。
- 2026-09-27：**韓文斷行修正**：CI 截圖確認三個系統的字型都正確（macOS 蘋方／Hiragino／Apple SD Gothic Neo、Linux Noto Sans CJK），
  但 WPF 與 Avalonia 都把韓文當成中文、在任兩個音節之間斷行（「초기화」被拆成「초／기화」）。
  改成在韓文音節與相鄰的非空白字元之間加上看不見的 U+2060（WORD JOINER），只在空格處斷行；
  數字加單位（「1일5시간」）、英文名字加助詞（「Claude의」）也連在一起。新增測試確認韓文畫面上每段文字都處理過。
- 2026-09-27：**第 4 階段進行中：其餘 7 種造型移植完成**（極簡玻璃、像素勇者、駭客終端、賽車儀表、魔法藥水、霓虹夜城、手寫便利貼）。
  - 用轉換腳本處理機械式差異，再手動修 37 個編譯錯誤：放射漸層改用相對座標、WPF 的旋轉／縮放以左上角為中心而 Avalonia 以元件中心為預設、
    `LayoutTransform` 改用 `LayoutTransformControl`、像素圖改用 `WriteableBitmap`、終端機的掃描線改成自己畫、陰影參數改名。
  - 和 WPF 版逐張比對截圖：8 種造型都一致；手寫便利貼的毛筆字在 Skia 下稍粗、行距稍大。
  - 沒有對話框的造型改用浮動泡泡（和 WPF 版一樣放在桌寵外側、尾巴指著說話的那隻，拖曳時跟著走）。
  - 右鍵選單加上「換造型」「今天心情如何？」。
  - Windows 上的 Avalonia 版：文字改成灰階反鋸齒（透明視窗不適合次像素）；微軟正黑體的「≈」經 Skia 在小字時會糊成一塊，
    Windows 上改用「~」表示推算值（macOS／Linux 照樣用「≈」）。
- 2026-09-27：**第 4 階段完成：設定頁**。Avalonia 版的設定頁和 WPF 版同樣的分區（造型（附即時預覽）、外觀、AI 服務、提醒、一般＋語言），
  用 Fluent 的開關、滑桿、按鈕；雙擊桌寵或選單「設定…」打開，改了立刻生效、稍後自動存檔。
- 2026-09-27：**第 5 階段：各系統整合**（`xplat/SentriPet.Desktop/Integration.cs`）。
  - 開機啟動：Windows 登錄檔 Run、macOS `~/Library/LaunchAgents/com.sentripet.app.plist`（`.app` 用 `open` 開）、
    Linux `~/.config/autostart/sentripet.desktop`；開發用設定檔（`--dev`）一律不動系統。
  - 通知：Windows 用 PowerShell 顯示 toast（不必另外裝執行環境）、macOS 用 `osascript`（文字當參數傳，不拼進指令）、Linux 用 `notify-send`。
  - 滑鼠穿透：Windows `WS_EX_TRANSPARENT`、macOS `NSWindow setIgnoresMouseEvents:`、X11（含 XWayland）用空的輸入區域；
    系統匣選單也有開關（穿透時唯一關掉的地方）。
  - 全螢幕時躲起來：Windows 沿用 WPF 版的判斷；macOS／Linux 沒有可靠的方法，設定頁不顯示這一項。
  - 只允許一個在執行：具名 Mutex，第二個開的會透過本機 named pipe 請第一個跳出來再自己結束（實測通過）。
  - 新增 `--selftest`：Avalonia 版自己的檢查（8 種造型、詳情卡、泡泡、設定頁、英文沒有中文、韓文斷行、開機啟動檔案格式、
    通知指令、單一執行），37 項；CI 在三個系統上都跑。
- 2026-09-27：**第 6 階段：打包**（`xplat/package.sh`）。不需要另外安裝 .NET 的單一執行檔：Windows zip、
  macOS `.app`（Apple 晶片與 Intel，ad hoc 簽章、不出現在 Dock）、Linux tar.gz（附 `install.sh`）。
  CI 在各自的系統上打包，再讓打包好的程式跑一次自己的 `--selftest`，通過才上傳成 Artifact（尚未公開發佈）。
  大小約 40 MB（macOS、Linux）。
  - **macOS 卡住的問題**：手寫便利貼要的楷體類字型（Kaiti、BiauKai、Klee、Nanum…）在 macOS 上是「用到才下載」的字型，
    無頭環境下文字排版會一直等，整個截圖步驟卡到被取消。改成 Mac 只用內建字型；自我測試加上看門狗，卡住時會報出卡在哪裡。
- 2026-09-27：**記憶體**：Avalonia 預設用 GPU 繪圖，工作集約 252 MB；改成和 WPF 版一樣用 CPU 繪圖（`--gpu` 可改回），
  Windows 上實測降到 **108 MB**、CPU 也少一半（0.56% → 0.26%）。GC 設定（非並行、ConserveMemory）沒有幫助。
- 2026-09-27：Linux 上桌寵的眼睛改用 X11 的全域游標位置（整個螢幕都跟著看）；macOS 仍只在滑鼠經過時跟著看
  （座標換算要在實機確認）。版本升為 **1.4.0**。
- 2026-09-27：**發佈 v1.4.0**（使用者同意）。新增 Release 流程：推送 `v*` 標籤 → 先建草稿 → 各系統打包並讓安裝檔跑自我測試
  → 全部通過才公開。這次 5 個檔案（WPF、win-x64、osx-arm64、osx-x64、linux-x64）全部通過。
  README 改版：安裝手冊（各系統步驟、第一次開啟、更新與移除）、使用方式、常見問題，並附上用範例資料畫的截圖（`docs/images`）。
- 2026-09-27：**第 7 階段試用開始**：這台電腦上的 Windows 版換成跨平台版（v1.4.0 的 win-x64 安裝檔，同一個安裝位置、
  同一份設定與開機啟動；WPF 版留在 `SentriPet-wpf.exe`，要換回來執行 `install.cmd`）。啟動正常、記錄檔沒有錯誤。
  - 發現安裝檔裡多了原生函式庫的除錯符號（`libSkiaSharp.pdb` 84 MB、`libHarfBuzzSharp.pdb` 20 MB），Windows 安裝檔因此特別大；
    打包時改成刪掉。
  - 實際使用的記憶體 149 MB，比開發時量的 108 MB 多：單一執行檔壓縮後，程式碼要解壓到記憶體裡；
    zip 本來就會壓縮，所以拿掉單一執行檔壓縮。改好後 Windows 安裝檔 66 → 41 MB，實際使用 **114 MB**、CPU 約 0.3%（WPF 版約 90 MB）。
    經使用者同意，v1.4.0 發佈頁上的 `SentriPet-1.4.0-win-x64.zip` 已換成這個新檔（程式碼相同，只差打包；上傳後重新下載比對 SHA-256 一致）。
- 2026-09-27：**功能追平 WPF 版**：系統匣／選單列圖示畫成果凍、高度 = 最低剩餘額度（AI 工作中多一個藍點）；
  Windows 通知改用開始選單捷徑的 AppUserModelID，顯示成 SentriPet 自己發的（原本顯示成 PowerShell）；
  右鍵選單補上透明度、每天隨機換造型；`--probe` 搬到共用核心。macOS 的眼睛改用 CoreGraphics 的全域游標
  （滑鼠經過桌寵時自動校正座標比例）；Linux 用 X11 的 EWMH 判斷全螢幕。WPF 版的介面測試（擺放位置、表情、詳情卡、說的話）
  移植過來，桌寵自我測試 37 → 70 項。
- 2026-09-27：**CI 在真的桌面上開程式**：新增 `--smoke-test`，實際開啟 15 秒後回報視窗、位置、動畫、系統匣、錯誤。
  三個系統都通過（Linux 用 Xvfb 虛擬螢幕，macOS 用 CI 本身的桌面）。順便抓到一個問題：沒有「主螢幕」的 X11 環境
  （虛擬螢幕、部分多螢幕設定）桌寵會停在左上角，改成改用第一個螢幕，煙霧測試也加上「第一次開在右下角」的檢查。
- 2026-09-27：**第 7 階段完成（2.0.0）**：使用者要求完成跨平台開發。跨平台版成為唯一版本，WPF 版退役：
  刪除 `src/App.cs`、`src/UI`、`src/Themes`、WPF 介面測試與 `build.cmd`（保留在 git 標籤 `v1.4.0` 與 v1.4.0 發佈頁）；
  共用核心拿掉 .NET Framework 的分支；`install.cmd` 改成用 .NET 10 SDK 發佈單一執行檔並安裝、`uninstall.cmd` 一併移除開始選單捷徑；
  CI 與 Release 流程拿掉 WPF 工作；README、CLAUDE.md 改寫；只有 WPF 版用到的 6 句翻譯移除。
  在這台電腦用新的 `install.cmd` 安裝 2.0.0：啟動正常、開始選單捷徑建立、記憶體約 128 MB。
- 2026-09-27：**發佈 [v2.0.0](https://github.com/daven55663/SentriPet-AI/releases/tag/v2.0.0)**（使用者同意）：
  win-x64 41 MB、osx-arm64 41 MB、osx-x64 43 MB、linux-x64 40 MB，四個安裝檔都先跑過自己的自我測試才發佈。
- 2026-09-27：**#9 Claude Code 狀態列橋接**（Linux 讀得到 Claude 用量、各系統的重置時間改用官方的）。
  - 查 Claude Code 文件確認：狀態列指令在每次回覆後收到 JSON，其中 `rate_limits.five_hour`／`seven_day` 有 `used_percentage`（0–100）
    與 `resets_at`（Unix 秒）；只有 Pro／Max 訂閱、而且第一次回覆之後才有。Windows 上透過 Git Bash（沒有就用 PowerShell）執行。
  - `SentriPet --statusline`：讀輸入、把官方數字存到 `~/.claude/sentripet-status.json`（放家目錄而不是 AppData：從 Claude 桌面 App
    啟動的程式在 AppData 新建的檔案會被 MSIX 轉到私人位置），再代為執行使用者原本的狀態列指令
    （用同樣的 shell、同樣的輸入），畫面照常；沒有原本的狀態列就顯示「5h 剩 76% · 週 剩 59%」。實測一次 0.1 秒。
  - 設定頁「連接 Claude Code 狀態列」：修改 `~/.claude/settings.json`（先備份一次原檔、保留其他設定與狀態列的 padding 等選項），
    關掉時原封不動還原；程式搬家時自動更新路徑，使用者自己在 Claude 拿掉時開關也跟著關。只有使用者自己按才會修改。
  - Claude 資料來源：狀態列比桌面版紀錄新時用官方的用量；重置時間一律用官方的（不再標 ≈）；沒有桌面版時（Linux）只用狀態列。
  - 測試：核心 +42 項（解析、代為執行原本的狀態列、開關與還原、搬家、壞掉的設定檔不修改、資料來源的各種組合），
    桌寵自我測試 +2 項（真的把程式當狀態列指令執行）。
- 2026-09-27：**右鍵選單整理**（使用者回報）：「換造型」和「今天心情如何？」是同樣 8 種造型的兩個選單，合併成一個「換造型」，
  每一項右邊用灰字標出心情，「交給命運吧（隨機）」和「每天隨機換一個」也放進來；選造型時桌寵照樣說「今天是『…』模式」。
  選單最上面的用量摘要改成每個 AI 一行（原本一行太長會被截斷）。選單改成可以離線建立：`--snapshot` 會畫出選單與子選單，
  自我測試檢查「只有一個換造型、沒有重複的心情選單、8 種造型都標出心情、目前的打勾」。README 截圖全部換成 2.x 的畫面。
- 2026-09-28：**發佈 [v2.1.0](https://github.com/daven55663/SentriPet-AI/releases/tag/v2.1.0)**（使用者同意）：狀態列橋接與選單整理；
  win-x64 41 MB、osx-arm64 41 MB、osx-x64 43 MB、linux-x64 40 MB。新增 `--connect-claude-statusline`／`--disconnect-claude-statusline`
  （開程式時直接開關橋接，給捷徑或腳本用）。依使用者要求在這台電腦開啟：用帶參數的捷徑經 explorer 啟動（在 Claude 桌面 App 的容器外），
  `settings.json` 加上狀態列指令、原檔備份為 `settings.json.sentripet-backup`；用範例資料實測已安裝的指令 0.1 秒。
- 2026-09-28：**推廣準備**（使用者要求：英文 README、示範動圖、GitHub 頁面、套件管理器）。
  - `README.md` 改成英文、原本的繁中搬到 `README.zh-TW.md`（兩份互相連結），英文版附英文介面的截圖（`docs/images/en/`）；
    修正 macOS 15 以後「右鍵 → 打開」已經不能略過未簽章 App 的說明、更新測試數量。
  - `--demo 檔案.gif`：用真的造型與範例資料逐格畫出 18 秒的示範動畫（平常的果凍 → 額度快過期還沒用完的著急表情 →
    其他 7 種造型），自己寫的 GIF 編碼器（每幕一組調色盤、有序抖色、每格只存變動的區域），約 2.4 MB；
    五種語言都能產生（日文、韓文版可用在各國社群）。自我測試會產生一個 GIF 再解碼、逐像素比對（+7 項）。
    `--social-card`：GitHub 分享連結時顯示的 1280×640 預覽圖。
  - 套件管理器：repo 本身當 Scoop bucket（`bucket/`）與 Homebrew tap（`Casks/`），`packaging/winget/` 是給 winget-pkgs 的設定
    （`winget validate` 通過）。Scoop 不用 shim（GUI 程式經過 shim 會跟著終端機一起被關），改成裝好直接啟動，
    開始選單捷徑由程式自己建立（通知需要）。Homebrew 安裝時移除隔離標記（沒有 Apple 開發者簽章）。
    新的 Package managers 流程在 Windows／macOS 上真的用 Scoop、Homebrew 安裝、跑自我測試、移除；
    發佈流程在發佈後自動更新這三種設定並觸發它。
- 2026-09-29：**開發路線圖**（使用者要求把討論過的功能全部排進時程）：建立里程碑 2.2（陪你用 Claude Code）、
  2.3（用量報告）、2.4（養成與自訂），13 個功能各開一個 issue（#14～#26），總覽在
  [#27](https://github.com/daven55663/SentriPet-AI/issues/27)。
- 2026-09-29：**#8 動畫的 CPU**（2.2）。新增 `--perf-test`：實際開桌寵，逐一量每種造型在每秒 30／15／1 格與隱藏時的 CPU。
  發現造型本身的計算幾乎不花 CPU（< 0.5%），成本幾乎全在繪製，而且跟幀數成正比：
  - 大卡片上的 `DropShadowEffect`：卡片裡任何一點變動（閃爍的圓環、倒數），整張卡片都要畫進圖層再模糊一次。
    改成 Border 自己的 `BoxShadow`（外觀相同）→ 極簡玻璃每秒 30 格時 17.5% → 4.7%、賽車儀表 24.6% → 7.5%、便利貼 13.7% → 1.6%。
  - 賽車儀表每格都重建三條發光弧線（彈簧動畫的數值永遠有微小變化）→ 指針真的動了才更新；
    駭客終端的掃描線每格捲動、外殼頻繁閃爍，都會讓整個發光螢幕重畫 → 掃描線固定、偶爾才閃。
  - 自動幀數：平常約每秒 16 格，滑鼠在上面、拖曳、說話、點擊、數字變化、換造型、AI 工作中時約 22 格；隱藏時停止。
  - 結果（平常狀態、130%）：賽車儀表 26.8% → 2.1%、極簡玻璃 15.3% → 2.3%、便利貼 14.7% → 1.8%、駭客終端 14.1% → 1.0%、
    果凍 7.8% → 2.9%、霓虹 6.9% → 4.2%、藥水 5.6% → 3.9%、像素 2.5% → 0.3%。
  - 順便發現：以較高 DPI 離線繪製時，Avalonia 畫帶 BoxShadow 的 Border 會漏掉 DPI 縮放（卡片 1 倍、內容 1.5 倍）；
    截圖、示範動畫、設定頁預覽改成 96 DPI 加縮放轉換（`Snapshots.Draw`），自我測試 +6 項檢查縮放繪製。
    真正的桌寵視窗不受影響（實際截圖確認）。
- 2026-09-29：**2.2 的功能**（使用者要求完成 #8 與整個 2.2）：
  - #17 勿擾時段：時段（跨午夜的時段算開始那天）與星期、右鍵選單暫停 1 小時；期間不跳通知、不主動說話，
    新的「快用掉」等級與週報總結等勿擾結束才說。核心 `Quiet`。
  - #15 用完預測、#16 額度利用率週報：核心 `UsageHistory` 記下每個額度的變化（數字變動時與每 5 分鐘一點），
    照最近一小時（每週額度六小時）的速度、而且最近 20 分鐘還在動時才預測；懸停卡片顯示，剩 45 分鐘時提醒一次。
    週／月額度重置時記下那一期的最後用量（存在設定資料夾的 report.json，關機時跨過重置也會用關機前的數字補記並標明），
    桌寵說一句總結、可跳通知，設定頁顯示最近 8 期長條圖與平均。
  - #14 AI 做完或在等你：查 Claude Code 文件確認 hooks 格式——Stop hook 印出 JSON 可能擋住 Claude 結束、
    UserPromptSubmit 的輸出會變成對話內容，所以 `SentriPet --hook` 什麼都不印、結束碼一律 0。
    Stop 每次回覆都會觸發，所以從對話紀錄找最後一次提問的時間，超過 30 秒的任務才提醒；Notification 只接要你確認與在等你輸入。
    Codex 用 config.toml 最上層的 `notify`（JSON 在最後一個參數），從 sessions 紀錄的 task_started 算時間；
    原本就有的 notify 程式會照常執行。事件寫在 `~/.claude`、`~/.codex` 底下（避開 MSIX 的 AppData 轉存），桌寵每秒讀新的行。
    實測 hook 執行約 60 毫秒。
  - 測試：核心 396 → 477 項、桌寵自我測試 86 → 99 項（含把程式當 hook 執行的端到端測試）。版本 2.2.0。
- 2026-09-29：發佈 v2.2.0（使用者同意）；版本說明附上開發與測試環境（使用者要求）：Intel Core Ultra 7 265KF（20 核）、64 GB、
  Windows 11 專業版 25H2（26200.9457）、3 台 1920×1080 螢幕（100%）、.NET SDK 10.0.401、Avalonia 12.1.3、
  Claude 桌面版 2.9939.4（Claude Code 2.1.284）、Codex 26.924。#8 的 CPU 數字都是在這台量的。
- 2026-09-29：依使用者要求在這台電腦更新到 2.2.0 並開啟「AI 做完或在等你時提醒」（新增 `--connect-agent-hooks`，經 explorer 啟動）。
  使用者的 Codex 設定原本有 Codex 桌面版 computer use 的 `notify`（`codex-computer-use.exe turn-ended`），已記下並由 SentriPet 照樣代為執行；
  確認 config.toml 只改了 notify 那一行、Claude 的 settings.json 只多了 hooks，備份都是原檔。新增這種格式的測試（核心 480 項）。
- 2026-09-29：**右鍵選單整理**（使用者回饋）：不常動的開關（永遠在最上層、滑鼠穿透、會說話、額度提醒通知、催我用完週額度、
  開機自動啟動）只留在設定頁（系統匣選單仍保留滑鼠穿透，關掉它的唯一途徑）；換造型下面新增「額度利用率（週報／月報）」子選單：
  每個週／月額度一行「這期用了 X%，上期 Y%」，以及「查看完整報告…」（打開設定頁並捲到長條圖）。自我測試 +3 項，README 截圖與說明更新。
  使用者接著問能不能不用跳到設定頁就看圖表：子選單直接顯示每個額度最近 8 期的長條圖＋這期（空心、中性藍色，還沒結束不算好壞）與
  「上期／平均／這期」，滑鼠停在長條上有日期與數值；長條圖抽成 `ReportChart`，設定頁也加上「這期」那根。
- 2026-09-29：發佈 v2.2.1（使用者要求）：右鍵選單整理、選單裡的額度利用率圖表、`--connect-agent-hooks`；版本說明同樣附上開發與測試環境。
- 2026-09-29：開發環境整理成固定的一頁（`docs/environment.md`、`docs/environment.zh-TW.md`，含 CI 的系統映像：
  Windows Server 2025、macOS 26 Apple 晶片、Ubuntu 24.04），README 最上方加上連結徽章（使用者要求）。
- 2026-09-29：**2.3 的功能**（使用者要求「開始執行 2.3 版本實作」）：
  - #18 用量報告：核心 `TokenLedger` 讀 Claude Code 對話紀錄（`~/.claude/projects`）與 Codex 的 sessions，只取 token 數、模型、資料夾，
    不碰對話內容。最近 31 天、每個檔案記住讀到哪裡（之後只讀新的行）；Claude 同一則回覆會寫好幾行，用訊息 id＋requestId 去重、留最大的；
    Codex 的 token_count 是累計值，取相鄰兩筆的差。報告視窗：額度利用率、每天 token（7／30 天，依 AI 堆疊）、專案排行、模型。
  - #19 API 等值費用：官方價格表（2026-09-29 查的 Anthropic、OpenAI 價格頁）存成內嵌的 `prices.json`，型號用最長前綴比對；
    設定資料夾放一份 `prices.json` 就能更新價格。價格表上沒有的模型（例如 codex-auto-review）列出來、不計入。
  - #20 週報圖：1200×675 PNG 存到「圖片／SentriPet」：這週 token、API 等值、最常用的模型、額度利用率、每天小圖表，加上桌寵。
  - #21 系統匣顯示數字：圖示畫成最低的剩餘 %（顏色綠／黃／紅、沒資料是「?」、AI 工作中有藍點），縮到 16 px 也看得清楚；
    「只顯示在系統匣」時桌寵收起來，點圖示再叫出來（沒有系統匣的 Linux 桌面忽略這個選項）。
  - #22 給其他程式用：`usage.json`（有版本號；數字變了才寫、至少每分鐘寫一次，先寫暫存檔再換掉；關掉就刪除）；
    本機網頁 `UsageServer` 只聽 127.0.0.1，只接受 Host 是 127.0.0.1／localhost／[::1] 的 GET（避免 DNS rebinding），不送 CORS 標頭；
    `/` 是給 OBS 瀏覽器來源的透明網頁（用量條或桌寵，網址參數調整），`/usage.json`，`/pet.png`（桌寵現在的樣子；桌寵隱藏時自己推進動畫）。
    格式與範例寫在 `docs/usage-json.md`。冒煙測試真的用 HTTP 取一次 JSON 與桌寵畫面。
  - 測試：核心 480 → 556 項、桌寵自我測試 99 → 113 項、冒煙測試 7 → 9 項。版本 2.3.0。
- 2026-09-29：發佈 v2.3.0（使用者要求）：四個安裝檔各自自我測試後發佈，Scoop／Homebrew／winget 安裝測試通過；
  版本說明附上開發與測試環境（版本與 2.2.1 相同）。winget 的分支 `daven55663.SentriPet-2.3.0` 已放在 fork，PR 由使用者送出。
- 2026-09-29：**懸停卡片換語言後留著中文**（使用者回報，日文與英文的截圖）：卡片只在版面改變時重建、平常就地更新數字，
  但額度名稱（5 小時、每週）與最下面的操作提示是建卡時寫進去的，判斷要不要重建的簽章又不含語言。簽章加上語言與額度名稱；
  自我測試 +2 項（換成英文後卡片會重建、上面沒有中文）。
- 2026-09-29：依使用者要求在這台電腦更新到 2.3.0（含上面的修正），並開啟系統匣顯示剩餘 %、輸出 usage.json、直播畫面（OBS）；
  「只顯示在系統匣」沒開（會把桌寵收起來）。修改前的設定備份成 `settings.json.before-2.3`。確認真實記錄檔無錯誤、
  usage.json 有三個 AI 的數字、`http://127.0.0.1:47291/` 的 JSON 與桌寵畫面都有回應。
- 2026-09-29：發佈 v2.3.1（使用者要求）：懸停卡片換語言的修正；版本說明同樣附上開發與測試環境。
- 2026-09-30：**2.4 開始**（使用者要求「開始 2.4 開發」），順序：#25 → #23 → #24 → #26（小的、互不相依的先做）。
  - #25 自訂台詞：設定資料夾的 `lines.json`，先依語言（或 `all`）再依事件分組，共 18 種事件，各有可以用的記號；
    `Lines` 的每一句都經過 `Choose`：有自訂的就用自訂的（`"mix": true` 和內建的混著說）。記號不屬於該事件的那句略過並列在設定頁，
    整個檔案讀不懂就全部用內建的。檔案改了幾秒內生效（每 2 秒最多看一次修改時間）；第一次「開啟台詞檔」寫入內嵌的範例。
    韓文照樣經過 `L.Finish`。說明 `docs/custom-lines.md`。核心測試 556 → 581 項、自我測試 115 → 116 項。
  - #23 養成與成就：issue 強調「不要設計成用越多越好」，所以 `UsageHistory` 多記一個「提早幾小時用完」（`EmptyHours`：
    這期第一次看到 100% 到重置的時間）。每期週／月額度結束的經驗值：≥ 90% 且沒有提早超過 12 小時用完 30、太早用完只有 15
    （比 70～90% 的 20 還少）、40～70% 10、更少 3；每天打開 +3；10 個成就（精準規劃、不浪費、細水長流、聽勸、重新振作、
    雙管齊下、天天見…）另有加分。等級門檻 20·n·(n+1)（Lv 2 = 40、Lv 5 = 400、Lv 10 = 1800）。存在 progress.json；
    第一次開啟時用週報已有的紀錄補算（不宣布，只說一句「已經是 Lv N」）。果凍桌寵依等級戴上蝴蝶結、星星徽章、小花、皇冠，
    Lv 10 金色輪廓與光暈（都是靜態的，不增加每格的繪製）；懸停卡片顯示 Lv；設定頁「成長與成就」有經驗值條與成就列表、可以關掉。
    升級與成就在週報總結之後一則一則說，間隔 9 秒，勿擾時段不說。核心測試 581 → 621 項、自我測試 116 → 123 項；
    `--snapshot` 多畫 `pet_growth.png`（Lv 1～10）。
  - #24 自訂造型：設定資料夾的 `themes/<資料夾>/theme.json`＋圖片。格式是「每個 AI 一張卡片，卡片上用座標擺元素」：
    image（依心情各一張：great／good／worried／low／empty／unknown／working，可以 bob／breathe）、text（記號 {name} {pct} {reset}…）、
    bar、ring、rect，還有 `when`（工作中／有資料…才顯示）和 `meter`（講哪個額度）；顏色可以寫 level／provider。
    解析與檢查在 Core（`ThemeSpec`，可以寫核心測試），畫在桌面端（`CustomTheme`）。只有資料、不執行任何東西；
    圖片只能在造型資料夾裡（擋掉 `..`、絕對路徑、非圖片副檔名）、最大 8 MB／4096×4096，讀取時再真的解碼一次，解不開的只略過那張。
    theme.json 壞掉整個造型不能用、元素寫錯只略過那個元素，原因都列在設定頁，不會當掉。範例「小雲朵」（七種表情，用 System.Drawing 畫的）
    放在 `examples/themes/cloud`，也內嵌在程式裡：第一次「打開造型資料夾」時寫進去。右鍵選單、設定頁、每天隨機都包含自訂造型；
    `--snapshot` 畫出範例（`custom_cloud_*.png`）。核心測試 621 → 659 項、自我測試 123 → 133 項。說明 `docs/custom-themes.md`。
  - #26 多帳號：設定裡多一份帳號清單（種類、資料夾、名稱、顏色），每個是一隻獨立的桌寵（provider id `claude-2`、`codex-2`…）。
    Codex：啟動官方 `codex app-server` 時把 `CODEX_HOME` 設成那個資料夾（由 Codex 回答那個帳號的用量，我們不碰憑證），
    也讀那個資料夾的 sessions。Claude：桌面版只記錄登入的帳號，所以額外帳號只能靠狀態列——狀態列連接改成可以指定資料夾：
    指令多一個 `--claude-dir <資料夾>`，數字存在那個資料夾的 `sentripet-status.json`，使用者原本的狀態列記在帳號裡照常執行；
    連接／關掉／啟動時修復都和預設帳號同一套（先備份、保留其他設定）。額外帳號的桌寵用 `ClaudeProvider(account)`：只讀它的狀態列與
    `projects` 對話紀錄。設定頁「其他帳號」：選資料夾（系統的資料夾選擇視窗）、改名稱、選顏色、連接狀態列、移除。
    `--probe` 也列出額外帳號。用量報告與「AI 做完或在等你」目前只涵蓋預設帳號。核心測試 659 → 684 項、自我測試 133 → 135 項。
  - 版本 2.4.0；版本說明 `docs/releases/v2.4.0.md` 附上開發與測試環境（Claude 桌面版更新為 2.16120.0）。發佈要等使用者同意。
- 2026-09-30：發佈 v2.4.0（使用者要求）：四個安裝檔各自自我測試後發佈，Scoop／Homebrew／winget 安裝測試通過；winget 分支 `daven55663.SentriPet-2.4.0` 放在 fork，PR 由使用者送出。
  依使用者要求把這台電腦的桌寵更新到 2.4.0（install.cmd，經 explorer 啟動）：真實記錄檔無錯誤，養成從 Lv 1 開始（週報還沒有結束的週額度），2.3 的系統匣數字、usage.json、OBS 網頁、AI 做完提醒都保留。
- 2026-09-30：README 的示範動畫重做（使用者要求）：加上 2.2～2.4 的新功能，每段一個場景——AI 做完時跳起來、升級戴上配件（Lv 1→4→8→10）、
  週報圖、自訂造型（範例小雲朵）、公司帳號、自訂台詞，接著 7 種造型各 1.3 秒；共約 31 秒、各約 3.2 MB（原本 1.6 MB）。
- 2026-10-08：**熱補丁 2.4.1：Claude 用量停在舊數字**（使用者回報「Claude 使用量計算好像有問題」）。
  - 對照官方（desktop app 的 get_usage）：5 小時 21%、每週 29%；桌寵顯示 5 小時 0%、每週 26%，資料停在當天 02:31、標成舊資料。
  - 原因：Claude 桌面版（2.16120 之後）不再每 15 分鐘寫 `plan-usage-history.json`——10/1 還是每 15 分鐘，10/2 起只剩零星幾筆
    （10/8 那筆和桌面版 lockfile 同一秒，看起來是啟動時寫的）。推算要用「相隔 3 小時內的兩筆紀錄」校準 token→% 的比例、只看 3 天，
    紀錄變少後校準不到，推算整個停掉。狀態列連接也沒有資料：使用者是在桌面版的 Code 分頁用 Claude Code，那裡不跑狀態列指令。
    對話紀錄裡沒有官方的額度數字（只有 token 數）。
  - 修正：校準看 8 天（`ClaudeCodeUsage` 也保留 8 天）；每週額度可用相隔一天內的紀錄；校準結果存在 `claude-calibration.json`，
    沒有新的可校準時沿用；用了 Claude Code 卻推算不出來時標成舊資料並說明，不再顯示看似正常的舊數字。說明文字不再說「每 15 分鐘」。
  - 用真實資料驗證：5 小時 31.9%（官方 32%）、每週 30.3%（官方 31%），重置時間一致。核心測試 684 → 692 項。
  - 開發環境更新：Claude 桌面版 2.26454.2（Claude Code 2.1.293）、Codex 26.1002。版本 2.4.1。
  - 發佈 v2.4.1（使用者要求的熱補丁）：CI、四個安裝檔的自我測試、Scoop／Homebrew／winget 安裝測試都通過。
    這台電腦更新到 2.4.1：桌寵顯示 5 小時 37.3%、每週 31%，同一時間官方 39%／31%，不再是舊資料。
    winget 的 2.4.0 PR（microsoft/winget-pkgs#443980）政策檢查已豁免、等合併；合併後再送 2.4.1。
- 2026-10-08：**#28 造型自帶台詞、文字依狀態**（使用者要求「每個模式下有自己的文本」）。
  - 自訂造型的資料夾可以放 `lines.json`（格式和使用者的 lines.json 一樣），換上那個造型時桌寵就會說。`CustomLines` 拆出 `LineSet`
    （讀一份 lines.json）；同一個事件使用者的和造型的台詞一起說，只有每個寫了該事件的檔案都 `"mix": true` 才混進內建的。
    換造型都經過 `PetWindow.SetTheme`，在那裡接上。造型 lines.json 的錯誤列在設定頁那個造型底下（造型照樣能用）；
    「自訂台詞」那一列多一行「目前的造型附帶 N 句台詞」。
  - 文字元素也可以寫 `states`（每種狀態一段，和圖片一樣：working → 心情 → default → text），`text` 和每個狀態也能每種語言各一。
  - 範例造型「小雲朵」附上 5 種語言的台詞（聊天氣：每種心情、工作中、戳牠、打招呼）。核心測試 692 → 715 項、自我測試 135 → 139 項。
  - 修正（同一天）：檢查圖片時把文字元素的 `states` 也當成圖片檔去開，依狀態換的文字會被當成壞掉的圖片拿掉；只檢查圖片元素，加上自我測試。
    另外方塊（rect）寫 `provider`／`level` 這類會變的顏色時根本沒上色（2.4 起就這樣，說明文件卻說可以），補上並加自我測試。
- 2026-10-08：**Claude 5 小時重置時間卡住**（使用者：「我只想要知道我離 5 小時更新還有多久」，卡片整個下午都是「即將重置」）。
  - 對照官方（get_usage）：5 小時用了 22%、20:19 重置；桌寵 85.9%、15:20 重置（已經過了）。
  - 原因：桌面版最後一筆紀錄是 02:31（5 小時閒置），之後第一則 Claude Code 回覆（10:20）開了一個 5 小時視窗、15:20 結束；
    推算只往後接一輪，15:20 之後新的一輪沒接上，用量也把 02:31 之後所有 token 算進同一輪。
  - 改成一輪接一輪（`ClaudeProvider.CurrentWindow`：上一輪結束後的第一則回覆開下一輪，直到現在這一輪），用量只算現在這一輪；
    全部結束、之後沒再用就歸零、不倒數。狀態列那條路也一樣。修正後 5 小時 24.6%、20:20 重置（官方 21～22%、20:20）。核心測試 715 → 721 項。
  - 使用者問能不能像 Codex 一樣拿到精準值：Codex 有官方的本機介面（app-server）；Claude 只有桌面版的紀錄檔（現在很少寫）和
    Claude Code 狀態列（只有終端機的 `claude` 會執行，桌面版的 Code 分頁不會，所以這台電腦的 `sentripet-status.json` 從沒出現過）。
    官方面板的數字是桌面版用登入資料向伺服器要的，本機沒有存；SentriPet 不讀登入資料，所以只能推算。
- 2026-10-08：版本 2.5.0（使用者要求發佈）：#28 造型自帶台詞、文字依狀態、方塊的動態顏色、Claude 5 小時一輪接一輪。
  版本說明 `docs/releases/v2.5.0.md` 附上開發與測試環境（版本沒變）。核心測試 721 項、自我測試 139 項。
  - 發佈 v2.5.0：CI、四個安裝檔的自我測試、Scoop／Homebrew／winget 安裝測試都通過。這台電腦更新到 2.5.0，記錄檔無錯誤。
    winget 的 2.4.0 PR（microsoft/winget-pkgs#443980）還在等合併；合併後直接送 2.5.0（略過 2.4.1）。
- 2026-10-08：**#29 Codex 更新後串接的通知程式找不到**。這台電腦的記錄檔 10/1～10/8 有 41 行
  `chained codex notify: … codex-computer-use.exe … 系統找不到指定的檔案`。
  - 原因：連接時記下的 Codex 桌面版 notify 是 `…\OpenAI\Codex\runtimes\cua_node\b63ee7ee40c23b77\…\codex-computer-use.exe turn-ended`，
    Codex 更新把版本資料夾換成 `3dd31cfff853001c`。10/8 16:36 Codex 又改寫了 config.toml：自己的新版程式放最前面，
    用 `--previous-notify ["…SentriPet.exe","--hook","codex"]` 執行 SentriPet。SentriPet 認不得：設定頁以為沒連接，
    再開一次開關會把包著 SentriPet 的那串記成原本的程式，兩邊互相呼叫。
  - 修正（`AgentHooks`）：認得被包住（`WrappedAt`，算已連接；搬家只改裡面那段；關閉只拿掉 SentriPet）；Codex 自己會執行的同一個程式
    （檔名和參數相同、版本不同）不再串接也不再記著；記下的程式的版本資料夾被換掉時到最新的那個找（`FindMoved`），
    找不到就不執行、設定頁提示（`MissingChain`）；串接的程式帶 `SENTRIPET_CODEX_CHAINED`，再叫起 SentriPet 時什麼都不做。
    hook 每次執行都重讀 config.toml 決定要不要串接；啟動時 `Repair` 整理記下的程式。沒有動使用者的 config.toml。
  - 核心測試 721 → 738 項（照 Codex 寫的格式）、自我測試 139 項。
- 2026-10-08：版本 2.5.1（使用者要求發佈）：只有 #29 Codex 通知程式的修正。版本說明 `docs/releases/v2.5.1.md`
  附上開發與測試環境（版本沒變）。核心測試 738 項、自我測試 139 項、煙霧測試 8 項（「第一次開在右下角」只在沒有存過位置時檢查）。
  - 版本提交的 CI 在 Windows 失敗：Claude 5 小時推算的 5 項測試少算了 token（macOS、Linux 同一輪都過）。原因是新的一輪從第一則回覆
    取到分鐘起算，加總卻只算「晚於起點」的回覆，那則回覆剛好在整分鐘（測試在 09:33:00 執行，測試資料都落在整分鐘）時就漏掉。
    2.5.0 起就有，實際使用時很少碰到（時間戳帶毫秒）。`CurrentWindow` 改成也回傳開啟這一輪的回覆，從它之前開始加總；
    加上固定在整分鐘的測試（沒修正時失敗、修正後通過）。核心測試 738 → 741 項。這個修正也放進 2.5.1。
  - 發佈 v2.5.1：CI、四個安裝檔的自我測試、Scoop／Homebrew／winget 安裝測試都通過。這台電腦更新到 2.5.1
    （本機 GIF 版 `local/animated-themes` 合併 main 後安裝），記錄檔無錯誤，設定裡記著的舊版 computer-use 已清掉。
    winget 的 2.4.0 PR（microsoft/winget-pkgs#443980）還在等合併；合併後直接送 2.5.1。
- 2026-10-09：**#30 Codex 即時查詢失敗（舊版 Codex）**。第一次在 Mac（Apple 晶片）上從原始碼編譯執行（.NET 10.0.401 SDK），
  記錄檔每次都有 `codex live query: Invalid request: invalid type: map, expected unit`，只能退回本機紀錄。
  - 原因：這台的 Codex 是 VS Code 擴充附的 `codex-cli 0.151.0-alpha.7.2`，它的 `account/rateLimits/read` 不接受參數；
    SentriPet 帶了 `{"excludeResetCreditDetails":true}` 就整個被拒絕。直接對它試：`params: null` 或不帶 `params` 都正常回傳。
  - 修正（`CodexProvider.QueryLive`）：回應是 `Invalid request…` 時，在同一個連線改用不帶參數的查詢再問一次，新舊版都能用。
    假的 app-server 加上 `--unit-params` 模擬舊版，新增測試（沒修正時失敗、修正後通過）。核心測試 741 → 742 項、自我測試 136 項（Mac）。
    修正後對實際帳號查到 Plus 方案、5 小時 0%、每週 9%。
  - 同一天也查了 #31：剛安裝時 Claude 一直顯示 0%（官方 40%／6%）。桌面版當天只寫了 3 筆（都是 0%），9/27 的用量全在聊天、
    沒有 Claude Code 回覆，所以算不出校準值；開啟 5 小時窗口的那次用量也不在 Claude Code 紀錄裡，重置時間晚了 23 分鐘。還沒改。
- 2026-10-10：**#31 Claude 推算不出來時，說明看不到什麼、可以怎麼做**。
  - 隔天再看：桌面版從 10/9 22:32 之後將近兩小時都沒再寫紀錄（不是每小時一筆），官方已經 56%／8%，桌寵還是 0%。
    本機（`~/.claude`、桌面版資料夾）找不到其他官方用量（`rate_limits`、`five_hour`…都沒有）。
  - 預設換算比例（#31 的第 4 點）先不做：用 get_usage 對照同一晚的 Claude Code token，23:09 是 40%／25.9 萬加權 token、
    00:24 是 56%／93.2 萬，比例差 2.5 倍（開窗口的那次用量看不到，長對話的快取讀取權重也可能不準），寫死預設值會差 20～30 個百分點。
    要分方案也得讀 `~/.claude.json`（有 `organizationType`，但也有 email），不值得。
  - 說明多加三種提示（`ClaudeProvider.Fetch`，用「；」接在原本的說明後面）：推算不出來時說要等桌面版再記錄一次，有終端機的
    `claude` 且沒開狀態列時提示可以開；5 小時是從 Claude Code 第一則回覆起算時，註明聊天或網頁的用量看不到、可能更早重置；
    每週重置時間推算不出來時，提示可以在 設定 → AI 服務 填。四種語言的翻譯。核心測試 742 → 746 項（在 GitHub CI 上跑）。
- 2026-10-16：**#34 狀態圖片編輯器、「AI 做完了」狀態**（使用者要求：一個角色是大分類、每個動作是細分類，用拖曳的方式把動態圖放進自訂的狀態）。
  - 新視窗 `StateEditorWindow`（設定 → 造型 → 自訂造型 →「編輯狀態圖片」）：左邊把造型資料夾當圖庫（`ThemeSpec.Pictures`，子資料夾一組），
    右邊 8 種狀態，由上往下先符合的先用。拖曳用 Avalonia 12 的 `DragDrop.DoDragDropAsync`／`DataTransfer`（文字格式帶檔名）；
    從檔案總管拖進來的圖片先複製到造型資料夾（同名就加「(2)」）。也可以先點圖再點狀態。每次選完立刻存，正在用的桌寵立刻換圖。
  - 選擇存在造型資料夾的 `states.json`，不改作者的 `theme.json`（JSON 改寫會弄丟註解）：依狀態蓋過「主要圖片元素」
    （第一個有 `states` 的 `image`，否則第一個 `image`）的圖；`ThemeSpec.Authored` 記住 theme.json 原本的圖，編輯器顯示「造型原本的／你選的」並可還原。
    寫錯的狀態、找不到的圖、資料夾外的路徑都列進造型的問題。全部還原就刪掉 states.json。
  - 新狀態 `done`：`CheckAgentEvents` 收到比較久的「做完了」時呼叫 `Theme.AgentDone`，`CustomTheme` 那張卡 30 秒內用 `done` 的圖和文字
    （優先於 working；安靜時段也換圖，只是不說話）。檢查圖片時也順手修了 `MainPicture`／`Picks` 指到被拿掉的壞圖。
  - 48 句新字串的四種語言翻譯；`--snapshot` 多輸出 `state-editor.png`。核心測試 746 → 758 項、自我測試 139 → 149 項。
- 2026-10-16：**#35 造型新增「催你快用」狀態 `useit`**（使用者：「沒有催促趕緊用 AI 的狀態，就是每週更新快到了要趕緊使用」）。
  時機和「快重置了趕快用」提醒一樣（`UseItLevel` > 0：最後兩天剩 30%、最後一天剩 10%、最後六小時剩 5% 以上；關掉提醒就不會出現）。
  優先順序 done > working > useit > 心情：已經在用了就不必催。編輯器的狀態改照實際的優先順序排列（AI 做完了排第一），
  沒有圖時的說明也分清楚（工作中、催你快用沒圖時照心情；心情沒圖時用預設圖）。核心測試 758 → 762 項。
- 2026-10-16：版本 2.6.0（使用者要求發佈，並把使用方式寫進 README）：#34 狀態圖片編輯器與「AI 做完了」、#35「催你快用」，
  以及 2.5.1 之後的 #30（舊版 Codex 的即時查詢）、#31（Claude 推算的說明）。兩份 README 的「使用方式」多一節
「用拖曳替狀態換圖」，附編輯器截圖（`docs/images/state-editor.png`、`docs/images/en/state-editor.png`，用 `--snapshot` 產生）。
  編輯器的狀態名稱「工作中」改用獨立的「正在工作」（英文原本沿用狀態文字的小寫 working）。
  開發環境更新：Claude 桌面版 2.42304.0（Claude Code 2.1.299）、Codex 26.1013、Windows 組建 26200.9711。
  - 發佈 v2.6.0：CI、四個安裝檔的自我測試通過；套件管理器測試 Scoop、winget 通過，Homebrew 失敗——不是程式的問題，
    而是 Homebrew 新版的 `brew style` 規定 cask 要用 `postflight_steps` 取代 `postflight`（Cask/InstallSteps）。
    cask 與 `update-manifests.py` 的範本改成 `postflight_steps` 裡的 `run "/usr/bin/xattr"`（路徑用 `{{appdir}}`），
    加 `must_succeed: false`：沒有隔離標記時 xattr 會回傳錯誤，新的 `run` 預設會因此中止安裝（舊的 system_command 不會）。
    改完後套件管理器測試全部通過（Scoop、Homebrew、winget 都裝得起來並通過自我測試）。這台電腦更新到 2.6.0（本機的 GIF 版，記錄檔無錯誤）。
    winget 的 2.4.0 PR（microsoft/winget-pkgs#443980）還在等審核；合併後直接送 2.6.0。
- 2026-10-22：**#36 桌面版和終端機登入不同的 Claude 帳號**（使用者：終端機 CLI 是工作帳號、桌面版是私人帳號，都指向同一個資料夾，桌寵分不出各自用了多少）。
  - 兩者都寫 `~/.claude/projects`；桌寵把終端機狀態列（工作帳號）的官方數字套到桌面版（私人帳號）的用量上，推算也把兩邊的 token 加在一起。
  - 依據：Claude Code 每一行對話紀錄都有 `entrypoint`（桌面版 `claude-desktop`、終端機 `cli`、SDK `sdk-cli`、VS Code `claude-vscode`）。
    `ClaudeCodeUsage` 記下每則回覆的來源（只在回覆那一行、或還不知道來源時才找，100 MB 的紀錄不多掃），`Only` 決定算哪些，
    `ActiveWithin` 依各來源的檔案寫入時間判斷「工作中」。
  - 設定「終端機是另一個 Claude 帳號」（`claudeCliSeparate`）：`ClaudeProvider` 只算桌面版的回覆、不再套用狀態列；
    `ClaudeProvider.ForCli()`（id `claude-cli`，排在 Claude 後面）用狀態列的官方數字，其他來源的回覆接續 5 小時視窗。
    「AI 做完或在等你」的 hook 從對話紀錄末尾讀 `entrypoint` 記進事件（`entry`），`AgentEvent.PetId` 交給對應的桌寵。
  - 用這台電腦的真實資料驗證：桌面版 5 小時 42.6%、21:23 重置（官方 43%、21:19），每週 67.1%（官方 66%）；
    Claude CLI 是工作帳號的 1%／2%。用量報告的 token 統計還沒分帳號。核心測試 762 → 778 項。
  - 追加（同一天）：使用者貼上終端機 `/usage`：這一輪 5 小時 42%、本週 6%，桌寵的 Claude CLI 卻是 0%／1%。
    原因一：狀態列在開著的對話裡一再重畫，帶的是那個對話最後一次回覆時的數字（16:12 的 0%），卻記成重畫的時間；
    現在用對話紀錄最後一則回覆的時間（`ClaudeStatusLine.LastReplyAt`），比較舊的數字不會蓋掉新的。
    原因二：16:12 之後工作帳號的用量全來自 SDK（`sdk-cli`，約 194 萬加權 token），不會執行狀態列；
    `FromBridge` 改成在兩次官方數字之間用 token 推算，換算比例用這個帳號自己的歷次官方數字校準（存在狀態列檔的 `history`，
    校準存成 `cli:fh`、帳號是 `<id>:fh`）；Claude CLI 在校準出來之前先借用桌面版帳號的比例並註明。核心測試 778 → 785 項。
- 2026-10-30：**#37 偵測不到 Gemini 桌面版**（使用者回報）。偵測清單只認 Gemini CLI（`~/.gemini`、`gemini` 指令）；
  Windows 的桌面版裝在 `%LOCALAPPDATA%\Google\Gemini`，資料在 `%APPDATA%\gemini`。加進偵測，名稱改為「Gemini」。
  桌面版的資料夾（略過快取與登入資料）沒有用量或額度的欄位，所以和其他沒有用量來源的工具一樣只列在設定頁，可以用外掛接上。核心測試 785 → 788 項。
- 2026-11-04：**#38 自訂造型播放 GIF 動畫**。之前只在這台電腦的本機分支試用，為了讓自動更新（#39）裝的正式版也能播，移進主線。
  - `GifFrames` 用 SkiaSharp 的 `SKCodec` 依 GIF 的覆蓋規則合成每一格，一次解碼並縮到元素大小的兩倍保存（大張 GIF 也只占幾 MB），
    只在後面的格子還需要時才留著合成用的底圖；每格停留時間取檔案的設定，至少 20 毫秒、最多 4 秒（只播一次的 GIF 最後一格常寫好幾分鐘）。
  - `CustomTheme` 在每一格的動畫時鐘裡換格；圖片元素的 `speed` 可以是一個數字，或依圖片檔、狀態、`default` 分別設定（0.05～5），
    `ThemeSpec.SpeedFor` 依序找圖片檔、目前狀態、`default`。狀態圖片編輯器的圖庫與狀態格也會播放。
  - 核心測試 788 → 794 項；自我測試加上「每一格都解得出來、停太久的那格最多 4 秒」與「造型裡的 GIF 會動、速度照 speed」。
- 2026-11-04：**#39 自動更新**（使用者：像一般 App 一樣，打開時偵測到新版本就問要不要更新；選擇預設開啟、可以關掉）。
  - `Updater`（核心）：每天一次（啟動後 40 秒先看一次）向 GitHub 的 `releases/latest` 查詢，User-Agent 是 `SentriPet/版本`，不帶任何用量資料；
    開發用設定檔不自動檢查，勿擾時段與前景是全螢幕程式時延到下一個小時。設定 `checkUpdates`（預設開）、`skippedVersion`、`lastUpdateCheck`。
  - 依安裝方式決定「現在更新」怎麼做：`install.cmd` 或自己解壓縮的 Windows 版下載 zip，核對 GitHub 公布的大小與 SHA-256（asset 的 `digest`），
    把執行中的程式改名成 `.old`（Windows 允許改名、不允許覆寫），複製新檔案，失敗就換回舊的；再用 `--updated-from 舊版 --wait-pid 舊行程`
    啟動新程式，新程式等舊的結束才搶單一執行的鎖，下次啟動清掉 `.old` 和下載的檔案。Scoop、winget 在看得到的命令視窗裡執行
    `scoop update sentripet`／`winget upgrade`（不替使用者接受任何條款），Homebrew 執行 `brew upgrade --cask sentripet`，之後再啟動；
    macOS／Linux 自己下載的版本與從原始碼建置的版本只開發佈頁。winget 自己替換會讓 winget 記錄的版本落後、之後被降級，所以交給 winget。
  - 視窗 `UpdateWindow`：只列發佈說明裡「這一版的變化」那一段（去掉 Markdown），「現在更新／稍後／略過這個版本」；略過的版本只有自己按「檢查新版本」時才會再出現。
  - 測試：核心 794 → 863 項（版本比較、排程、略過、releases JSON、說明、安裝方式判斷、各套件管理器的指令、對本機假伺服器下載與驗證、替換與失敗時換回）；
    自我測試加上更新視窗；另外在這台電腦用 `--install-update` 實際跑一次：發佈成單一檔案放到暫存資料夾，假的 GitHub 提供 99.0.0，
    下載、驗證、替換後新程式自動啟動，煙霧測試全部通過、`.old` 留著、新檔案到位。
  - 第一個能自動更新的是 2.7.0；之前的版本沒有這個功能，要再手動更新一次。
- 2026-11-04：準備發佈 **v2.7.0**（自動更新 #39、GIF 動畫 #38、兩個 Claude 帳號 #36、Gemini 桌面版 #37）。版本號改為 2.7.0，
  開發環境更新為 Claude 桌面版 4.16336.0（Claude Code 2.1.317）、Codex 26.1027；核心 863 項、自我測試 158 項、煙霧測試 8 項全部通過。
- 2026-11-04：**v2.7.0 發佈**：四個安裝檔自我測試通過、`releases/latest` 指向 2.7.0，每個檔案都有 GitHub 公布的 SHA-256。
  這台電腦用新的自動更新實際更新：桌寵啟動 41 秒後查到 2.7.0、跳出視窗，使用者按「現在更新」後 17 秒內完成下載、驗證、替換，
  新版自動啟動（記錄檔「updated from 2.6.0 to 2.7.0」），`.old` 已清掉，自訂造型照常載入。
  套件管理器測試：Scoop、winget 通過；Homebrew 失敗——Homebrew 現在只從信任過的第三方 tap 載入 cask（`brew trust daven55663/sentripet`），
  工作流程、README、發佈說明和更新視窗的 Homebrew 說明都加上這一步，再重跑一次套件管理器測試。
- 2026-11-11：**#40 讀不到 Claude 桌面版的用量**（使用者回報）。Claude 桌寵一直顯示「找不到用量紀錄：請開啟 Claude 桌面版」，終端機帳號的 Claude CLI 則正常。
  - 原因：商店版 Claude 桌面版（5.1231.2.0）把資料從套件的虛擬化資料夾 `%LOCALAPPDATA%\Packages\Claude_pzs8sxrjxfjjc\LocalCache\Roaming\Claude`
    搬到 `%LOCALAPPDATA%\Claude-Data\claude_pzs8sxrjxfjjc`，舊資料夾只留下 `.user-data-left` 標記檔。`plan-usage-history.json` 的格式沒有改變
    （`version`、`samples`，10/14 以來的 66 筆都還在），但桌寵只找 `%APPDATA%\Claude` 與 LocalCache 兩處，所以找不到檔案。
  - 修正：`ClaudeProvider.HistoryCandidates()` 加上 `%LOCALAPPDATA%\Claude-Data\Claude_*\plan-usage-history.json`；舊位置保留給還沒搬資料的版本，
    `FindHistory()` 原本就會在找到的檔案中取最新的一份。
  - 驗證：核心測試增加 3 項，共 866 項（舊版位置、新版位置、兩份都在時讀較新的那份），自我測試 158 項全部通過；`--probe` 讀到桌面版 16:04 的真實紀錄。
    以 `install.cmd` 重新安裝後，Claude 桌寵恢復顯示，來源為「Claude 桌面版快取」，每週 97%。
- 2026-11-11：準備發佈 **v2.7.1**（#40 修正）。版本號改為 2.7.1，開發環境更新為 Claude 桌面版 5.1231.2.0（Claude Code 2.1.322）、Codex 26.1106；
  核心 866 項、自我測試 158 項、煙霧測試 9 項全部通過。這是第一個透過 2.7.0 的自動更新推送的版本。
- 2026-12-02：**#41 Gemini 桌面版與 agy（Antigravity CLI）分開**、**#42 AI 清單改成資料並從 GitHub 更新、通用的狀態列橋接**（使用者：兩者額度分開，希望都接上；之後有新 AI 能不能不必每次改程式）。
  - 調查：agy 的額度只在記憶體裡，本機記錄檔只寫「doRefreshQuota」不寫數字；它的本機服務（127.0.0.1，`GetUserStatus`）要安全權杖，SentriPet 不讀權杖。
    agy 的更新紀錄寫著自訂 `statusLine` 指令會拿到即時額度，設定格式是 `{type, command, padding, stack_with_default}`，額度欄位有 `remaining_fraction`、`reset_time`、`reset_in_seconds`；
    掛鉤指令在 Windows 經過 `cmd.exe`，所以狀態列指令照 cmd 的寫法。Gemini 桌面版的本機資料（Local Storage、Session Storage）完全沒有額度欄位。
  - `Catalog`：偵測清單由程式碼改成 `src/Core/catalog.json`（內嵌），每天檢查新版本時順便從 GitHub 下載同一個檔案，日期較新才換上；
    每一項都檢查：id、各語言名稱、顏色、只在家目錄或程式資料夾下找資料夾、指令名稱只在 PATH 查找不執行、狀態列設定檔必須是家目錄下的 .json，不合規則的略過。
  - `ToolStatusLine`：`SentriPet --statusline --tool <id>` 只保存找到的額度（剩餘比例、重置時間、名稱）與欄位名稱（不存值，日後辨識新格式用），
    對話標題、路徑、費用都不存；Connect／Disconnect／Repair 比照 Claude 狀態列（先備份、保留使用者原本的狀態列）。`StatusLineProvider` 依保存的額度畫桌寵，
    agy 寫入對話資料夾時顯示「工作中」。設定頁「AI 服務」多了「連接 agy 狀態列（官方額度）」。
  - Gemini 改成「Gemini 桌面版」（說明額度只在 Google 伺服器上）與「Gemini CLI」兩項，另加 Antigravity（IDE）偵測。核心測試 863 → 920 項。
  - 實機驗證（使用者要求自己開來測）：在終端機分頁以沙盒模式開 `agy --sandbox -i`（沒有同意信任專案資料夾、問一句不用工具的話），agy 一啟動就執行狀態列。
    實際格式是 `quota.{gemini-5h, gemini-weekly, 3p-5h, 3p-weekly}.{remaining_fraction, reset_in_seconds, reset_time}`，另有 `plan_tier`（Google AI Pro）；
    沒用過的第三方模型額度 `reset_time` 是 1970、`reset_in_seconds` 是 0。據此修正：1970 當作還沒開始（沒有重置時間），視窗長度先看名稱（5h、weekly），
    名稱依介面語言（「Gemini 5 小時」「第三方模型 每週」），而且 agy 每次送來的順序不同（Go 的 map），改成固定順序：工具自己的模型在前、第三方在後、短的視窗在前，
    大數字才不會跳。正在執行的桌寵從本機網頁 usage.json 讀到 agy：Google AI Pro，Gemini 5 小時剩 97.5%、每週剩 97.9%，重置時間與 agy 一致。核心測試 920 → 933 項。
- 2026-12-02：**#43 Claude 的推算在換方案、換模型之後偏高**（使用者：換成 Max 之後，桌寵是不是還照 Pro 在算）。
  - 調查：百分比本身來自桌面版的紀錄，換方案後自然是新方案的數字，會受方案影響的只有兩筆紀錄之間的推算。桌面版帳號（Claude 回報為 Pro）當時的官方數字是
    5 小時 16%、每週 57%，桌寵卻推算成 68% 與 75%，每週重置時間推成 22:00（官方 23:00）。偏高有三個原因：token 加權除了 Sonnet、Haiku 一律算 1 倍，
    前一天大量使用的 Fable（API 價格為 Opus 5.5 的 2.5 倍）和 Opus 5.5 被當成同價；換算比例（多少加權 token 等於 1 個百分點）用 8 天內的紀錄一起擬合，而 11/24–25 每個 token 讓每週數字
    上升的幅度約為 12/1 的 3.5 倍，舊紀錄把比例拉高，這正是換方案時會遇到的情形；桌面版很少寫出相隔 3 小時內、又都低於 100% 的兩筆紀錄，
    5 小時的比例一直沿用很久以前的校準。重置時間早一小時，則是因為推算取歸零區間的中點，而桌面版其實在額度重置的那一刻就會寫一筆紀錄。
  - 修正：`ClaudeCodeUsage.ModelFactor` 以 prices.json 的輸入價格除以 Opus 4.5 的 5 美元，作為各模型 token 的加權倍數，表上沒有的模型照家族推定；
    `ClaudeProvider.Fit` 找出前後比例差最多的時間點，兩邊各至少上升 4 點且相差超過 2 倍時，只採用之後的紀錄，換方案後桌面版再記錄一兩次就會跟上；
    `FiveHourPerWeekly` 以同一輪 5 小時內兩筆紀錄的上升點數，比出 5 小時對每週的倍數（這台電腦約 6.4），5 小時沒有足夠紀錄時改用每週比例乘上這個倍數；
    每週重置時間在歸零區間不超過 6 小時時，取區間內最後一個整點。
  - 驗證：核心測試由 933 項增加為 953 項，與自我測試 158 項全部通過。以 `install.cmd` 重新安裝後，正在執行的桌寵顯示 5 小時 20.6%、每週 60.1%，
    官方同時為 18% 與 57%，每週重置時間週四 23:00 與官方一致。
- 2026-12-02：**#44 重置券**、**#45 Claude 的方案**、**#46 Grok Build**（使用者：新的 AI 能不能自動偵測、各家的方案、官方發的重置券能不能記錄，而且各家都要做）。
  - 調查：Codex 的 app-server 協定（`codex app-server generate-json-schema`）在 `account/rateLimits/read` 的回應裡有 `rateLimitResetCredits`
    （`availableCount` 與每張的 `title`、`grantedAt`、`expiresAt`、`status`），SentriPet 原本帶 `excludeResetCreditDetails` 只為省下明細查詢，張數也沒有讀。
    這台電腦的 Codex 帳號實際有 2 張「Full reset (Weekly + 5 hr)」，分別在 12/13 與 12/26 到期。Claude 桌面版的用量頁、Claude Code 狀態列、agy 狀態列
    （欄位形狀見已存的 shape）與 Copilot 快取目前都沒有重置券欄位。Claude Code 的 `~/.claude.json` 在 `oauthAccount` 下記有 `organizationType`
    （`claude_max`）與 `organizationRateLimitTier`（`default_claude_max_5x`），不是登入憑證檔。Grok Build（xai-org/grok-build，開源）的狀態列只帶上下文與費用，
    但每次經代理程式與用戶端協定（Agent Client Protocol, ACP）的擴充 `x.ai/billing` 查詢額度後，會在 `$GROK_HOME/logs/unified.jsonl` 寫一行 `billing: fetched credits config`，內含 `creditUsagePercent`、
    `currentPeriod`（類型與起訖）、`prepaidBalance` 與 `subscriptionTier`。
  - 重置券：`ResetCreditInfo` 為各家共用的資料；Codex 每 6 小時或張數改變時才要明細，其餘只問張數並沿用到期日。`ResetCreditInfo.Find` 在任何官方資料
    （Claude Code 與其他工具的狀態列、Copilot 快取、Grok 記錄、外掛回應，外掛也可用 `"resetCredits": "$.路徑"` 指定）裡尋找重置券欄位，
    數字、清單或物件都讀得懂，狀態列的資料檔一併保存。官方沒有提供時，設定頁新增「重置券」區塊，可替任何一家手動登記到期日。
    卡片顯示張數與最早到期日；剩 3 天與最後一天各提醒一次（併入「催我用完週額度」的開關，事件 `resetCredit` 可自訂台詞）；快用完的提醒會提到重置券；
    `usage.json` 多了 `resetCredits`。報表在各家的週額度提前重置時記錄實際時間與 `early`，同時少了一張官方重置券、或有手動登記的重置券時記為 `resetCredit`，
    手動登記的會扣掉最早到期的那張。重置時間只是估算（Claude 桌面版）時，數字須由 20% 以上歸零才算提前重置，避免推算誤差造成誤判。
  - 方案：`ClaudeProvider.PlanOf` 只從 `.claude.json` 截出 `oauthAccount` 物件，讀兩個欄位，每 10 分鐘最多讀一次；終端機帳號、其他帳號（各自的資料夾），
    以及桌面版與終端機為同一帳號時的桌面版都會顯示。
  - Grok Build：`GrokProvider` 由記錄檔尾端每次往前讀 256 KB，找到最新一筆額度紀錄為止（記錄檔上限 5 MB），檔案沒有變就不重讀；週期類型或起訖決定每週或每月，
    期間已結束時歸零並推到下一期，預付點數寫在卡片說明。依原始碼的格式與測試資料實作，這台電腦沒有安裝 Grok Build，尚未以真實帳號驗證。
  - 驗證：核心測試由 953 項增加為 1026 項（Codex 對假伺服器的明細與張數、各種欄位形狀、狀態列與外掛、手動登記與日期解析、提前重置與存讀、方案、
    Grok 記錄格式與 650 KB 之外的舊紀錄），自我測試 158 項、煙霧測試 8 項全部通過；`--probe` 讀到真實的 Codex「重置券 2 張（最早 12/13 05:05 到期）」與 Claude 的 Max 5x，
    四種語言的卡片與設定頁截圖確認版面。版本號改為 2.8.0，一併發佈 #41～#46。
- 2026-12-02：**官方網站、GitHub 主題標籤、授權改為 GPL-3.0**（使用者：規劃收入、曝光與防止改包裝轉賣，先做網站、斗內入口與 GPL-3.0）。
  - 授權：`LICENSE` 改為 GPL-3.0 全文（取自 GitHub 的授權 API），README、套件管理器清單（Scoop、winget 與產生清單的程式）、組件的版權字串一併改為
    GPL-3.0-or-later；提交紀錄只有作者本人與發佈機器人，可以改授權。2.8.0 以前的版本仍是 MIT，README 有註明。
  - 網站：`site/` 為不需建置工具的靜態網頁，英文首頁、繁中首頁與兩篇額度查詢教學，含標題與描述、canonical、hreflang、Open Graph、
    schema.org（SoftwareApplication、TechArticle）與 sitemap；下載按鈕依瀏覽者的系統指向最新版本的安裝檔。`pages.yml` 在網站變更與每次發佈後部署，
    版本號取自最新的發佈，圖片從 docs/images 與 assets 複製。以本機伺服器預覽，桌面與手機寬度都沒有水平捲動，圖片全部載入。
  - GitHub：倉庫首頁連結指向網站，主題標籤補到 20 個。
  - 斗內：使用者提供 PayPal.me 連結後，加入 GitHub 的 Sponsor 按鈕（`.github/FUNDING.yml`）、兩份 README 的徽章與「支持開發」一節、網站首頁的支持區塊與頁尾，
    以及設定頁「一般」的「支持 SentriPet」（PayPal、官方網站、GitHub）。各處都寫明是自願贊助、不提供商品或服務；台灣的 PayPal 帳號之間無法互相付款，
    繁中版另外說明台灣使用者可以用按星星與分享支持。
- 2026-12-02：**網站改版：用桌寵說故事的捲動互動**（使用者：網站太陽春，希望像 Apple 官網一樣捲動時有產品介紹的互動；配色維持）。
  - 依 Anthropic 官方的 frontend-design skill 先定設計：桌寵就是產品，整頁用牠的心情說故事，唯一的大型捲動互動是「你的額度，過一天」——
    捲動時桌寵肚子裡的額度下降，表情依序由開心、皺眉、冒汗轉為睡著，重置後充滿，最後敲鬧鐘提醒用掉週額度；其餘只保留回應訪客的動作
    （眼睛跟著游標、滑過時跳一下），拿掉原本一格格的表情符號卡片與標題中單一字詞的漸層。字型改用各系統的顯示字型（Mac 的 SF Pro、Windows 的
    Segoe UI Variable），不必下載。
  - 桌寵以 SVG 依 PetTheme 的身體路徑、眼睛、腮紅、眉毛、汗滴座標重畫，心情門檻與 App 相同（60%、30%、12%）；額度液面有緩慢的波浪，
    畫面外與「減少動態效果」時停止。捲動故事原本用 IntersectionObserver，快速捲動會跳過最後一步，改為每次捲動找出已越過畫面中線的步驟。
  - 本機預覽桌面與手機寬度：四頁都沒有水平捲動（修正了下載卡片中的指令讓手機版變寬的問題），主控台沒有錯誤。
  - 瀏覽量：網頁預留 `<!--analytics-->`，儲存庫變數 `GOATCOUNTER` 設定後，部署時才放入 GoatCounter（不用 cookie、不收集可辨識個人的資料）；
    常見問題說明網站只統計瀏覽次數。
- 2026-12-02：**3.0 手機版的規劃與開發路線圖**（使用者：3.0 要結合 iOS 與 Android 手機，像股票小工具一樣不必打開 App 就能看到；
  小工具、推播、動態島與 App 內桌寵都要，區網與加密中繼都做，採原生 Swift 與 Kotlin）。
  - 規劃寫在 `docs/plan-3.0-mobile.md`：手機只負責顯示，資料由桌面版產生「用量快照」（`usage.json` 第 1 版的子集合，不含電子郵件、路徑與對話標題），
    以 QR code 配對的 32 位元組金鑰做 AES-256-GCM 加密，經區網或只看得到密文的中繼（Cloudflare Workers）送到手機；推播內容同樣加密，在手機上才解開。
    iOS 以 WidgetKit 與 ActivityKit、Android 以 Glance 與 FCM 實作，App 內桌寵以原生畫布繪製 `theme.json`。
  - 費用：Android 的開發與在 GitHub Releases 發佈都免費；iOS 可用免費帳號在自己的 iPhone 上開發，推播、TestFlight 與 App Store 需要
    Apple Developer Program（每年 99 美元）。GitHub Sponsors 不支援台灣的收款人，贊助沿用 PayPal。
  - GitHub：建立里程碑 3.0、置頂的路線圖 #47 與五個階段 #48～#52，兩份 README 加上「下一版預告」；2.2～2.4 的路線圖 #27、
    已決定保留現狀的 #7，以及 2.2～2.4 三個已完成的里程碑一併關閉。
- 2026-12-02：**網站：更新紀錄與未來規劃、支持按鈕的特效**（使用者：官網要說明每期更新與未來要做的；斗內按鈕要有 RGB 特效、按星星要有星星閃爍）。
  - 新增中英文「更新紀錄與未來規劃」頁：上方列出規劃（手機版 3.0、winget 審核中、接上更多 AI 工具、安裝檔數位簽章評估中），下方以時間軸列出 1.4.0 到 2.8.0 每一版的重點，
    連到 GitHub 的完整說明；首頁的導覽、版本說明與頁尾、教學頁與 sitemap 都加上連結。
  - 斗內按鈕滑過時外框為流動的彩虹、光暈依序變色，按鈕本身保留原本的漸層；按星星的按鈕滑過時周圍有九顆星星輪流閃爍（減少動態效果時靜止顯示）。
  - 預覽時發現瀏覽器沿用快取的舊樣式表：樣式表與程式改帶 `?v=__BUILD__`（部署的提交編號），每次部署都會換新。
- 2026-12-02：**#48 3.0 階段一：桌面版的手機同步**（使用者：開始製作 3.0）。
  - 用量快照：`PhoneSnapshot` 取 `usage.json` 第 1 版的子集合，各 AI 的代號、名稱、顏色、方案、各額度的剩餘 %、重置時間與是否推算，重置券只留張數與最早到期日，
    另附最近 10 筆做完與等待紀錄（一小時內）與這台電腦的區網位址；不含狀態文字與錯誤訊息（可能有路徑或電子郵件）、資料夾名稱與重置券名稱。數字變了立即重新加密，沒變也每分鐘一次。
  - 加密：32 位元組的配對金鑰以 HKDF-SHA256 推導出 AES-256-GCM 金鑰、中繼頻道與權杖；訊息為 0x01、12 位元組 nonce、密文與 16 位元組 tag，第一個位元組作為附加驗證資料，
    去掉它就是 CryptoKit 的 combined 格式。配對金鑰存在 `phone.json`，不放 `settings.json`（使用者常把它貼到問題回報）。
  - 區網服務：`PhoneServer` 與 OBS 的本機網頁分開，聽 0.0.0.0:47292，只回應帶正確權杖的 `GET /sentripet/v1/snapshot`，內容是密文；權杖以固定時間比對，同時最多 8 個連線。
  - QR code：自己實作編碼器（第 1～40 版、四種錯誤更正等級、依罰分挑遮罩），不加套件。55 組不同長度與等級的樣本全部由 OpenCV 解回原文（涵蓋第 1～37 版），
    設定頁截圖裡實際畫出來的 QR code 也解得回配對連結；三組圖案的指紋寫進核心測試，之後改壞會立刻發現。
  - 設定頁新增「手機」區塊：手機同步（預設關閉，說明傳送與不傳送的欄位）、同一個 Wi-Fi 時直接傳（Windows 防火牆的提示事先說明）、顯示 QR code（三分鐘後自動收起，
    關閉設定頁也收起）、換新金鑰；四種語言的翻譯，韓文與日文截圖確認版面。
  - 共用測試資料 `mobile/shared/test-vectors.json`：固定的配對金鑰與推導值、四筆加密訊息、六種必須拒絕的訊息、配對連結與範例快照。C# 的核心測試與
    `node mobile/shared/check-vectors.mjs`（WebCrypto，與 .NET 無關的另一套實作）結果完全相同，CI 在 Linux 上也跑這個程式。
  - 文件：`docs/phone-sync.md` 與繁中版說明隱私、配對連結、金鑰、訊息格式、區網介面與快照欄位；兩份 README 的設定頁表格與資料來源一節補上手機同步。
  - 驗證：核心測試由 1027 項增加為 1097 項，自我測試由 158 項增加為 163 項，全部通過。mDNS（Bonjour）廣播改到階段二與 Android 的服務探索一起做、一起實測。
- 2026-12-02：**#49 3.0 階段二：Android App 第一版**（使用者：已安裝 Android Studio，先不連手機，直接用 Android 的建構工具製作）。
  - 專案在 `mobile/android`，以 Kotlin 與 Jetpack Compose 撰寫，支援 Android 8.0（API 26）以上。建構工具為 Gradle 9.6.0（wrapper 附 SHA-256 校驗）、
    Android Gradle Plugin 9.5.3、Kotlin 2.4.21 與 Compose BOM 2026.09.00；compileSdk 為 37（本機的 SDK 平台是 Android 17），targetSdk 先維持 36，
    因為以 37 為目標時連區網需要另外取得「區域網路」執行階段權限，留待實機測試時一併處理。Compose 1.13 需要 SDK 37.1，因此暫用 1.12，不另外下載 SDK 平台。
  - 格式與加密：`PhoneCrypto` 只用 Java 內建的 javax.crypto 實作 HKDF-SHA256 與 AES-256-GCM，`Pairing` 解析配對連結，`Snapshot` 以 org.json 解析快照。
    單元測試讀同一份 `mobile/shared/test-vectors.json`，7 項全部通過，C#、Node 與 Kotlin 三套實作的推導值、密文、必須拒絕的訊息與快照解析結果一致。
    配對金鑰以 Android Keystore 的 AES-GCM 金鑰加密後才存入 SharedPreferences，並關閉備份，因為還原到新手機時 Keystore 不會有這把金鑰。
  - 畫面：配對頁使用 Google Play 服務的 QR code 掃描器（不需要相機權限），也可以貼上連結；用量頁列出各 AI 的卡片、每個額度的剩餘 %、進度條、重置時間與倒數，
    重置時間過了就顯示已重置並視為 100%，另有重置券張數與最近的做完、等待紀錄。App 開著時每分鐘向電腦取一次，背景由 WorkManager 在有網路時每 15 分鐘取一次。
    常見的額度名稱（5 小時、每日、每週、每月）依手機語言顯示，其餘沿用電腦傳來的名稱。
  - 主畫面小工具以 Glance 實作：小尺寸只顯示剩最少的 AI 與重置時間，較大時每列一個 AI；資料超過 30 分鐘沒有更新時，頁尾改以紅字提醒。
    用量頁的「加到主畫面」按鈕直接請桌面放置小工具，小工具挑選畫面也有預覽。介面語言與桌面版相同（英文、繁中、簡中、日文、韓文），Android 13 以上可以在系統設定單獨選 App 的語言。
  - 模擬器實測（Android 17 映像檔，WHPX 加速）：核心測試程式新增 `--phone-demo`，以範例資料執行真正的 `PhoneSync` 與 `PhoneServer`，模擬器經 10.0.2.2 連到電腦。
    配對、經區網取得並解密快照、用量頁、小工具、連不到電腦時的提示（保留上次的數據）、解除配對、錯誤連結的提示，以及繁中與日文介面都已確認。
  - 實測時修正的問題：電腦的時鐘比手機快一點時，「更新於」會顯示成未來的時間，改為一分鐘內顯示「剛剛」；小工具的重置時間較長時百分比被截斷，改為先縮短重置時間；
    換語言或旋轉畫面時，App 會拿啟動時的配對連結重新配對並清掉已存的數據，改由一個只轉交連結的畫面接收配對連結（不留在最近使用清單），同一台電腦再次配對時也保留數據；
    連結欄位改用網址鍵盤，不自動修正。
  - CI 新增 Android 工作（Ubuntu、JDK 21、Gradle wrapper）：執行單元測試並建置除錯版 APK，APK 與測試報告保留 14 天。
  - 尚待實機確認：QR code 掃描、真實的 Wi-Fi 與 Windows 防火牆、背景更新的頻率與耗電；mDNS（NSD）服務探索也留到實機測試時一起做。
- 2026-12-02：**#49 Android App 改為 iOS 風格的用量環**（使用者：希望做成圓形的血條，一個方框放四個主要的 AI，整體要有 iOS 的美感）。
  - 外觀：新增 `Theme.kt`，採 iOS 的分組背景、圓角卡片（深色模式為深灰）、標籤與分隔線的顏色、系統的綠橙紅與藍色，字級依 iOS 的大標題 34、標題 17 等設定，
    淺色與深色跟隨手機設定，啟動時的視窗背景也分成兩套。按下列表時改為 iOS 的灰色底色，不用 Material 的漣漪效果。
  - 用量環：`Ring` 以圓頭弧線從正上方順時針填滿，底下是同色的淡色軌道，第一次出現時由空填到目前數字，之後數字變化也平滑移動；
    顏色沿用桌面版的門檻（剩 30% 以上綠、12% 以上橙、以下紅）。百分比的 % 字較小，估算值前加「≈」。
  - 用量頁：大標題，捲動後頂端改為置中的小標題列；「總覽」卡片並排四個主要 AI 的用量環，各 AI 的卡片則每個額度一列（小用量環、額度名稱、重置時間、百分比）。
    圖示原本用名稱的第一個字母，Claude、Codex、Copilot 都是 C 而分不出來，改為各 AI 顏色底上的白色果凍寵物。可下拉重新整理；
    重新整理、加到主畫面與解除配對集中在最後的清單，解除配對前先跳出確認框。
  - 主要的 AI：預設為電腦傳來的順序中前四個有數字的 AI，可在「總覽」的「編輯」面板改選（最多四個），App 與小工具共用；換一台電腦配對或解除配對時清除。
  - 配對頁：App 圖示、標題、三個編號步驟與藍色的掃描按鈕，貼上連結的欄位放在卡片裡；原本的一段說明拆成三個步驟，五種語言一起更新。
  - 小工具：Glance 不能畫弧線，用量環先畫成點陣圖，再把百分比疊在中間。`WidgetGrid` 依大小選排法：方形時 2×2、加寬時一整排、很矮時改為小環加上旁邊的名稱與百分比，
    放不下時減少顯示的數量；有空間時底部顯示更新時間，資料超過 30 分鐘沒有更新時改為紅字。背景為白色或深灰，Android 12 以上依桌面的圓角裁切，挑選畫面的預覽也改為四個用量環。
  - 測試：單元測試新增 7 項（主要 AI 的選法、各種大小的小工具排法），共 14 項全部通過。`--phone-demo` 新增範例組參數（a、b、c、mix），mix 有五個 AI，其中一個沒有數字。
    模擬器上確認淺色與深色模式、編輯面板、解除配對的確認框、配對頁、2×2／4×2／4×1 的小工具，以及繁中、日文、韓文與英文的版面。
- 2026-12-02：**#50 3.0 階段三：iOS App 第一版**（使用者：再來先做 iOS 版本的 App；缺套件可以直接下載）。
  - 專案在 `mobile/ios`，以 SwiftUI 與 WidgetKit 撰寫，支援 iOS 17 以上的 iPhone，外觀與規則和 Android 版相同（四個主要 AI 的用量環、30%／12% 的顏色門檻）。
    Xcode 專案由 XcodeGen 依 `project.yml` 產生，不放進 git。這台電腦沒有 Mac，建置與測試都在 GitHub Actions 的 Mac（macOS 26、Xcode 26.6）上進行。
  - 格式與加密：Swift 套件 `SentriPetKit` 以 CryptoKit 實作 HKDF-SHA256 與 AES-256-GCM，並負責配對連結、快照解析與主要 AI 的選法。
    `swift test` 讀同一份 `mobile/shared/test-vectors.json`，12 項全部通過，C#、Node、Kotlin 與 Swift 四套實作的推導值、密文與解析結果一致。
  - 儲存：配對金鑰放在 Keychain（只限這台裝置，開機後第一次解鎖即可讀取），App 與小工具透過 App Group 共用金鑰、快照與主要 AI 的選擇。
    刪除 App 後 Keychain 的項目仍會留著，因此另以 App Group 裡的旗標判斷是否已配對，重新安裝時不會沿用舊的金鑰。
  - 畫面：配對頁可用 App 內的掃描器（VisionKit）、相機 App（`sentripet://pair` 連結）或貼上連結配對；用量頁為 iOS 的分組清單，「總覽」並排四個主要 AI 的用量環，
    下方是各 AI 的額度、重置時間、重置券與最近的做完、等待紀錄，可下拉重新整理，並在「編輯」面板改選主要的 AI。App 在前景時每分鐘向電腦取一次，背景由 BGAppRefresh 更新。
  - 小工具：主畫面有小（2×2）、中（一排四個）、大（四個用量環加上各額度的倒數）三種，鎖定畫面有圓形（剩最少的 AI）、長方形（三個用量環）與一行文字。
    資料超過 10 分鐘沒有更新時，小工具會自己向電腦取；額度重置的時刻另外排一筆時間軸，重置後立即改為 100%。
  - 文字：`Localizable.xcstrings` 由 `make-strings.py` 從 Android 的 `strings.xml` 產生，五種語言與 Android 版一致，iOS 專用的幾句寫在該程式裡。
  - CI 新增「iOS app」工作（macos-latest）：執行 `swift test`，以 XcodeGen 產生專案並建置模擬器版，再由 `ci-simulator.sh` 啟動 `--phone-demo` 的真實手機服務（127.0.0.1），
    在 iPhone 17 Pro 模擬器（iOS 26.5）上配對、確認 App 存下五個 AI 的快照，並截取四種語言、淺色與深色、編輯面板與所有小工具的畫面。
  - 檢查截圖時修正的問題：冷啟動時 `.task` 與畫面轉為前景都會啟動更新迴圈，後者取消了前者進行中的連線，被當成「連不到電腦」顯示；改為迴圈已在執行就不重開，
    取消的連線也不記為問題，CI 另外檢查每次啟動都沒有記錄問題。區段標題與編輯面板的 AI 名稱原本使用階層式的 primary 樣式，在區段標題中呈灰色、在按鈕中呈藍色，改為標籤顏色。
  - 程式審查後修正：第一次使用 App 內掃描器時先詢問相機權限，因為尚未詢問前系統會把掃描器視為無法使用；備份還原到新手機時，偏好設定與快照會一起還原，但金鑰只存在原本的裝置，
    改為旗標與金鑰都在才算已配對，否則回到配對頁；主要的 AI 至少保留一個，因為全部取消時會改回預設的四個，與勾選狀態不一致（Android 版一併修正）；
    小工具向電腦取資料的總時間限制為 10 秒，背景更新為 20 秒；超出整數範圍的數字改為略過該欄位，不再使 App 中止。
  - 尚待實機確認：安裝到 iPhone 需要 Mac 與 Xcode（免費 Apple 帳號每 7 天要重新安裝）或 AltStore 等側載工具；真實 Wi-Fi 的區域網路權限、相機掃描與背景更新的頻率。
- 2026-12-02：**#51 3.0 階段四：在外面也能看、做完通知與十四天驗證**（使用者：人在外面也要隨時看到即時用量，App 做完時跳出通知；
  配對只需要第一次，之後最少每兩週驗證一次。驗證方式選「同一個 Wi-Fi 自動驗證」；中繼由專案部署一次、大家共用，也可以自架；iOS 推播先做好，
  沒有付費的 Apple Developer 帳號時只是沒有這項功能）。
  - 遠端通行證：桌面版另外產生 32 位元組的通行證，只放在同一個 Wi-Fi 取得的快照裡（`remote` 欄位）交給手機，中繼的副本不含通行證與區網位址。
    手機每次在電腦的 Wi-Fi 上取得快照，電腦、中繼與手機三方都把期限延長為 14 天；超過 14 天沒有回到電腦的 Wi-Fi，桌面版停止上傳並刪除中繼上的頻道，
    中繼也會在到期時自行刪除。藍牙需要手機在背景掃描、iOS 限制多，因此不採用。
  - 加密：中繼金鑰、頻道名稱、讀取與寫入權杖都由通行證以 HKDF-SHA256 推導，快照與通知以中繼金鑰 AES-256-GCM 加密；中繼只保存權杖的 SHA-256，
    看不到用量、AI 名稱與快照內容。測試向量新增 `remote` 區段，C#、Node、Kotlin、Swift 與中繼都以同一份檢查。
  - 中繼（`relay/`）：Cloudflare Worker 加上每個頻道一個 Durable Object，純 JavaScript、沒有相依套件，可在 Node 上測試。提供快照上傳與讀取、通知、手機的推播登記與刪除，
    並有大小與頻率限制（快照 64 KiB、每 20 秒一次；通知每 2 秒一次、每天 300 則；每個通行證最多 5 支手機）。推播走 APNs（ES256 權杖）與 FCM（服務帳戶換取 OAuth 權杖）。
    免費方案每天 10 萬次請求，一個人每天約數百次，約可容納兩百人；Wrangler 4.170.0 的 `wrangler dev` 在 Cloudflare 的 workerd 上試跑通過，部署需要使用者自己的 Cloudflare 帳號。
  - 桌面版：設定頁「手機」新增「在外面也能看」與中繼狀態；數字變動時最多每分鐘上傳一次、至少每 10 分鐘一次，Claude Code 或 Codex 做完、等待時送出加密通知。
  - Android：通行證以 Keystore 金鑰加密保存，存下的快照不含通行證；只用行動數據或電腦沒回應時改讀中繼的副本（標題顯示「經由中繼」），連 Wi-Fi 時縮短等電腦的時間。
    「在外面也能看」卡片顯示可用到哪一天（最後兩天橘色、到期紅色）與通知開關（Android 13 起先詢問通知權限），到期前兩天提醒一次。
    做完通知走 FCM，只有以 Firebase 專案的設定值建置時才啟用，否則完全不啟動 Firebase。單元測試新增 8 項（測試向量的 remote 區段、中繼位址、該顯示哪個問題，
    以及對本機假中繼的讀取與錯誤對應），共 22 項通過；模擬器上確認同一網路配對取得通行證、關掉桌面端後經由中繼取得用量、通知權限與到期提醒。
  - iOS：`SentriPetKit` 新增同樣的推導、解析與問題判斷（含測試）；通行證放在共用的 Keychain，App 與小工具都能改讀中繼。到期提醒是排在到期前兩天的本機通知，
    每次延長時一併移動。做完通知走 APNs，App 把裝置權杖登記到中繼，通知服務擴充功能（NotifyExtension）以通行證解開內容並寫成手機的語言；
    推播需要付費帳號才能簽署的 aps-environment 權限，`project.yml` 中已註明開啟方式，沒有時開關只提供到期提醒。
  - CI：Linux 新增中繼的 15 項測試與端對端測試（本機中繼、桌面版的手機同步、模擬手機：同一網路取得通行證、讀取中繼副本、登記推播並解開通知）；
    iOS 模擬器測試在配對後關掉桌面端，確認 App 改從本機中繼取得用量。
  - 尚待使用者處理：部署中繼（Cloudflare 帳號）後把網址寫入 `RelayClient.Official`；iPhone 推播需要 Apple Developer Program 與 APNs 金鑰；Android 推播需要 Firebase 專案。
- 2026-12-03：**網站頁尾的總瀏覽人數**（使用者：在網站頂部或底部加上總共瀏覽人數，怕影響美感，放底部也可以）。
  - 六頁的頁尾版權那一行最後加上「總瀏覽人數」（英文版為 visitors），數字取自 GoatCounter 的公開計數（`/counter/TOTAL.json`，整個網站一個總數，
    不含任何訪客的資料），依網頁語言加上千分位。`assets/visits.js` 只在部署時有放入 GoatCounter 的網頁載入；GoatCounter 尚未開啟
    「Allow adding visitor counts on your website」或連不上時維持隱藏，頁尾與原本相同。GoatCounter 的數字最多快取四小時。
  - 本機預覽以假的計數資料確認六頁都正確顯示、計數不存在時隱藏。
- 2026-12-03：**#57 Claude 推算的偏差：視窗起點、模型權重與偏差追蹤**（使用者：先修正計算方式，還是有偏差，追蹤這個偏差並且降到最低）。
  - 對照：15:35 官方（桌面版的 get_usage）5 小時 4%、每週 75%，桌寵顯示 1% 與 76.2%，5 小時在 20:34 重置（官方 20:30）。另以逐字稿的 token 與桌面版
    11-10 起的紀錄做回測，相鄰兩筆紀錄之間的上升點數對照桌面版帳號的加權 token。
  - 5 小時視窗：桌面版在額度重置時寫入的紀錄全部落在整 10 分鐘（15:50、18:20、21:30、15:10、20:10，今天官方為 20:30），16 個視窗裡第一則 Code
    回覆都在起點後 2～9 分鐘、從未早於起點，因此視窗起點由「第一則回覆取到分鐘」改為「所在的 10 分鐘」（`WindowStart`）。原本視窗最多晚 9 分鐘結束，
    這段時間的用量被算進舊視窗，造成重置後的 5 小時偏低。
  - 權重：直接用 API 價格（含正確的 5.2 價格）反而更差（平均誤差 3.7 點），因為額度上 Fable 5.2 與 Mythos 5.2 約為 Opus 5.5 的 3.5 倍，API 價格只有 2 倍。
    以兩個方案期間共 30 組紀錄擬合：快取讀取 3.5%、留一小時的寫快取 2 倍（對話紀錄的 `cache_creation.ephemeral_1h_input_tokens`），Fable 5.2 為
    Opus 5.5 的 3.5 倍、Mythos 5.2 為 3 倍（`planWeights`，其他型號仍依 API 輸入單價）。平均誤差由 1.81 點降到 0.67 點，最大誤差由 4.5 點降到 1.7 點；
    官方數字只到整數，兩筆相減本來就有正負 1 點，已接近這份資料能做到的程度。Mythos 5.2 只有 Max 期間的紀錄，3 倍與 3.5 倍在歷史上誤差相同，
    以今天下午 Opus 5.5 的六筆官方 5 小時數字（換算比例穩定在 3.25～3.54×10⁻⁶）取 3 倍：3.5 倍時今天的 5 小時偏低 2.2 點，3 倍時 1.4 點。長提示加權（超過 20 萬 token 的請求加倍）、近期加權與比值估計都試過，沒有更好，不採用。
  - 價格表：補上 Fable 5.2、Mythos 5.2（$8／$10／$0.20／$40）、Haiku 5.5，Sonnet 5.5 的快取讀取改為 $0.10；OpenAI 的 gpt-5.6-sol 改為 $5／$30，
    補上 gpt-6.2-astra、gpt-6.2-sol、gpt-6.1-sol。查詢日期改為 2026-12-03（Anthropic 與 OpenAI 的價格頁都重新核對）。
  - 追蹤偏差：`ClaudeProvider.Backtest` 對最近 8 天的每一筆官方紀錄，回推紀錄寫入前一刻推算會顯示的數字（前一筆紀錄加上中間的 token，比例只用當時已有的
    紀錄擬合），和紀錄本身相減；桌寵的說明寫出「每週的推算與最近 N 筆官方紀錄平均相差 x 點」，`--probe` 印出平均、最大與偏向，
    `SentriPet.Tests.exe --claude-backtest` 用這台電腦的資料跑同一套推算。狀態列（終端機帳號、其他帳號）的紀錄也一併追蹤。
  - 結果：逐筆預測（每一筆每週紀錄只用它之前已有的紀錄推算）11-12 以來的 20 筆，平均誤差由 2.34 點降到 0.79 點，最大由 11.3 點降到 2.4 點，
    偏向由 +1.50 降到 +0.08（換方案當天那一筆兩者都差很多，另計）；5 小時重置時間與官方相同。仍然看不到的是聊天、網頁或其他 App 的用量，以及換方案後到桌面版
    下一次記錄之前的變化。核心測試新增 12 項（視窗起點、一小時寫快取、實測份量與邊界、回推誤差與說明文字），共 1156 項通過。
- 還沒做、需要實機才能確認的：Mac／Linux 實體電腦上的長時間試用（拖曳、系統匣、通知、開機啟動、滑鼠穿透、macOS 的眼睛）；
  Linux 上的 Claude 用量要開啟「連接 Claude Code 狀態列」。