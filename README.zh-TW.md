# SentriPet

[English](README.md) | **繁體中文**．官方網站：**[daven55663.github.io/SentriPet-AI](https://daven55663.github.io/SentriPet-AI/zh-TW/)**

[![CI](https://github.com/daven55663/SentriPet-AI/actions/workflows/ci.yml/badge.svg)](https://github.com/daven55663/SentriPet-AI/actions/workflows/ci.yml)
[![Release](https://img.shields.io/github/v/release/daven55663/SentriPet-AI)](https://github.com/daven55663/SentriPet-AI/releases/latest)
[![License: GPL-3.0](https://img.shields.io/badge/license-GPL--3.0-blue.svg)](LICENSE)
[![Donate with PayPal](https://img.shields.io/badge/donate-PayPal-00457C?logo=paypal)](https://www.paypal.com/paypalme/OUTIEN)
[![開發環境](https://img.shields.io/badge/%E9%96%8B%E7%99%BC%E7%92%B0%E5%A2%83-Windows%2011%20%C2%B7%20Core%20Ultra%207%20265KF-0078D4)](docs/environment.zh-TW.md)

**SentriPet** 是放在桌面上的 AI 用量監控桌寵。它會自動偵測電腦上的 AI 工具（Claude、Codex、Copilot…），
即時顯示還剩多少額度、多久後重置，不用再一直點開「設定 → 用量」；每週額度快重置卻還沒用完時，還會催你把它用掉。
支援 **Windows、macOS、Linux**。

<p align="center"><img src="docs/images/demo.zh-TW.gif" alt="示範動畫：果凍桌寵顯示 Claude、Codex、Copilot 的剩餘額度；額度快重置還沒用完時著急提醒；Claude Code 做完時跳起來通知；升級戴上配件；週報圖；用圖片和 JSON 做的自訂造型；公司帳號；自訂台詞；接著展示另外 7 種造型" width="720"></p>

## 特色

- **一眼看到剩多少**：大數字是最短的額度（例如 5 小時），下面的小條是每週額度，還有重置倒數
- **8 種造型**，依心情切換，也可以設定每天隨機換；還能用圖片和 JSON 做自己的造型
- **多帳號**：公司和個人的 Claude Code、Codex 帳號可以各自一隻桌寵
- **會提醒**：用量越過門檻時提醒、額度重置時慶祝；每週額度快重置卻還剩很多時，桌寵會著急地催你用掉
- **AI 做完會告訴你**：Claude Code、Codex 做完較長的任務或在等你確認時，桌寵會跳起來通知你，等待時可以放心去做別的事
- **預測與報告**：「照目前速度約 15:40 用完」、每一期週額度實際用掉多少，最近 7／30 天每天、每個專案、每個模型的 token 數與換算成
  API 的費用，還能產生一張可以分享的週報圖
- **桌寵會成長**：有計畫地把額度用好（不是用越多越好），桌寵就會升級、戴上配件、解鎖成就
- **好串接**：系統匣／選單列圖示直接顯示剩餘 %，輸出 `usage.json` 給自己的腳本或 Stream Deck，還有給 OBS 用的透明網頁
- **多國語言**：繁體中文、简体中文、English、日本語、한국어，預設跟隨系統語言
- 可以拖到任何一個螢幕；開機自動啟動；看影片、玩遊戲的全螢幕畫面時自動躲起來
- 可用 JSON 外掛接上任何 AI 服務
- **只在本機讀取**用量資料，不讀取、也不傳送任何登入憑證
- 輕量：約 110 MB 記憶體，動畫約佔單核 1～4%（在[開發環境](docs/environment.zh-TW.md)量測）

## 畫面一覽

**8 種造型**（在桌寵上按右鍵 → 換造型）

<p align="center"><img src="docs/images/themes.png" alt="8 種造型：果凍桌寵、極簡玻璃、像素勇者、駭客終端、賽車儀表、魔法藥水、霓虹夜城、手寫便利貼"></p>

**滑鼠停在上面**：每個額度剩多少、什麼時候重置、資料來源與更新時間。
**額度快過期卻沒用完**：桌寵會著急（冒汗、鬧鐘、進度條閃爍），卡片上也會提醒。

<p align="center">
  <img src="docs/images/detail.png" alt="懸停詳情卡" width="400">
  <img src="docs/images/use-it.png" alt="額度快過期時著急的果凍" width="420">
</p>

**右鍵選單與設定頁**（雙擊桌寵開啟設定）

<p align="center">
  <img src="docs/images/menu.png" alt="右鍵選單與額度利用率" width="470">
  <img src="docs/images/settings.png" alt="設定頁" width="350">
</p>

**多國語言**（右鍵選單 → 語言 · Language）

<p align="center"><img src="docs/images/languages.png" alt="英文、日文、韓文介面"></p>

## 安裝手冊

### 用套件管理器安裝（推薦）

**Windows**（[Scoop](https://scoop.sh)）：裝好後桌寵會直接出現，之後用 `scoop update sentripet` 更新。

```
scoop bucket add sentripet https://github.com/daven55663/SentriPet-AI
scoop install sentripet
```

**macOS**（[Homebrew](https://brew.sh)）：裝到「應用程式」，之後用 `brew upgrade --cask sentripet` 更新。

```
brew tap daven55663/sentripet https://github.com/daven55663/SentriPet-AI
brew trust daven55663/sentripet
brew install --cask sentripet
```

Homebrew 只會從使用者信任過的第三方 tap 安裝軟體，所以第一次需要執行 `brew trust` 信任這個 tap，之後更新不必再做。
Homebrew 安裝時會移除 macOS 的隔離標記，所以不會出現「無法確認開發者」的阻擋（這個 App 沒有 Apple 開發者簽章）。

### 下載安裝檔

到 **[Releases](https://github.com/daven55663/SentriPet-AI/releases/latest)** 下載最新版：

| 系統 | 檔案 | 需求 |
|---|---|---|
| Windows | `SentriPet-<版本>-win-x64.zip` | Windows 10／11 |
| macOS Apple 晶片（M1～M4） | `SentriPet-<版本>-osx-arm64.zip` | macOS 12 以上 |
| macOS Intel | `SentriPet-<版本>-osx-x64.zip` | macOS 12 以上 |
| Linux | `SentriPet-<版本>-linux-x64.tar.gz` | x64、X11 或 XWayland 桌面 |

每個檔案都已經包含執行需要的一切，不需要另外安裝 .NET。
（1.x 版的 Windows 專用版本（WPF）仍可在 [v1.4.0](https://github.com/daven55663/SentriPet-AI/releases/tag/v1.4.0) 下載，但不再更新。）

### Windows

1. 下載 `SentriPet-<版本>-win-x64.zip`，解壓縮到一個固定的資料夾（例如 `%LOCALAPPDATA%\Programs\SentriPet`）。
2. 執行 `SentriPet.exe`。如果出現「Windows 已保護您的電腦」，按「其他資訊」→「仍要執行」（程式沒有數位簽章）。
3. 桌寵出現在螢幕右下角，系統匣也會多一個果凍圖示；開始選單會多一個 SentriPet，之後開機會自動啟動（設定 → 一般 可以關）。

**從原始碼安裝**（需要 [.NET 10 SDK](https://dotnet.microsoft.com/download)）：

```
git clone https://github.com/daven55663/SentriPet-AI.git
cd SentriPet-AI
install.cmd
```

`install.cmd` 會編譯、安裝到 `%LOCALAPPDATA%\Programs\SentriPet` 並啟動；移除請執行 `uninstall.cmd`。
從 1.x 版升級時設定會保留，程式直接換成新版。

### macOS

1. 下載對應晶片的 zip（Apple 晶片選 `osx-arm64`，Intel 選 `osx-x64`），解壓縮後把 `SentriPet.app` 拖到「應用程式」。
2. **第一次開啟**：這個 App 沒有 Apple 開發者簽章，macOS 會擋下來。在終端機執行下面這行就能打開：
   ```
   xattr -dr com.apple.quarantine /Applications/SentriPet.app
   ```
   或是先開一次（會被擋），再到「系統設定 → 隱私權與安全性」往下捲，按 SentriPet 旁邊的按鈕允許打開
   （macOS 14 以前也可以在 `SentriPet.app` 上按右鍵 →「打開」）。用 Homebrew 安裝就不需要這一步。
3. 桌寵出現在桌面上，選單列會有果凍圖示（不會出現在 Dock）。第一次跳通知時，macOS 可能會問要不要允許通知。
4. 開機自動啟動用的是 `~/Library/LaunchAgents/com.sentripet.app.plist`，設定 → 一般 可以關。

### Linux

```
tar xzf SentriPet-<版本>-linux-x64.tar.gz
cd SentriPet-<版本>-linux-x64
./install.sh
```

`install.sh` 會裝到 `~/.local/share/sentripet`、加進應用程式選單並啟動（不需要 root）。

- 需要有合成器的桌面才會是透明背景（GNOME、KDE、Xfce 等大多都有）。
- GNOME 要顯示系統匣圖示，需要「AppIndicator and KStatusNotifierItem Support」擴充；沒有系統匣時用桌寵的右鍵選單即可。
- 通知用 `notify-send`（Debian／Ubuntu：`sudo apt install libnotify-bin`）。
- Linux 沒有 Claude 桌面版：要看 Claude 的用量，請在 設定 → AI 服務 開啟「連接 Claude Code 狀態列」。

### 自動更新

自 2.7 版起，SentriPet 會自行檢查是否有新版本：程式啟動後不久先檢查一次，之後每天向 GitHub 查詢一次最新的發佈版本（Release），
查詢內容僅限版本資訊，不附帶任何用量資料。發現較新的版本時，程式會開啟一個視窗列出這一版的變化，並提供「現在更新」、「稍後」與「略過這個版本」三個選項；
選擇略過之後，每日的自動檢查不會再提示同一個版本，只有使用者自行查詢時才會再次出現，避免反覆打擾。

「現在更新」的實際做法依安裝方式而定，如下表所示。以 `install.cmd` 安裝或自行解壓縮的 Windows 版會直接下載新版壓縮檔，
先比對檔案大小與 GitHub 公布的安全雜湊演算法（Secure Hash Algorithm 256-bit, SHA-256）雜湊值，確認檔案未遭竄改後才替換程式並自動重新開啟；
透過套件管理器安裝的版本則交由 Scoop、winget 或 Homebrew 執行更新，使套件管理器記錄的版本與實際安裝的版本保持一致。
無論採用哪一種方式，設定、自訂造型與歷史紀錄都會保留。

| 安裝方式 | 按下「現在更新」之後 |
|---|---|
| `install.cmd` 或自行下載的 zip（Windows） | 下載新版、核對大小與 SHA-256，替換程式後自動重新開啟 |
| Scoop | 關閉 SentriPet，在命令視窗執行 `scoop update sentripet`，完成後重新開啟 |
| winget | 做法同上，改為執行 `winget upgrade`；新版本通常數天後才會收錄於 winget |
| Homebrew | 關閉 SentriPet，執行 `brew upgrade --cask sentripet` 後重新開啟 |
| 自行下載的 macOS 或 Linux 版 | 開啟 GitHub 的發佈頁，由使用者下載後覆蓋舊版 |

每日的檢查也會一併更新 SentriPet 認得的 AI 工具清單（見「之後出現的 AI 工具」）。自動檢查預設為開啟，可在設定頁「一般」分區的「自動檢查新版本」關閉；同一列的「立即檢查」與系統匣選單的「檢查新版本」則可隨時手動查詢，
此時也會再次提示先前略過的版本。為了不打擾使用者，勿擾時段內或前景為全螢幕程式時，每日的自動檢查會延到之後再進行。

### 更新與移除

- **更新**：2.7 版起可由程式自動更新（見上一節）。手動更新時，Scoop 用 `scoop update sentripet`、Homebrew 用 `brew upgrade --cask sentripet`（先在右鍵選單按「結束」）；
  自己下載的版本，下載新版覆蓋舊的檔案即可（Linux 重新執行 `install.sh`）。設定都會保留。
- **移除**：設定 → 一般 關掉「開機自動啟動」，右鍵選單按「結束」，再執行 `scoop uninstall sentripet`／`brew uninstall --cask sentripet`，
  或刪掉程式與設定資料夾（位置見最下面的「檔案位置」）。從原始碼安裝的 Windows 版執行 `uninstall.cmd` 即可。

## 使用方式

### 第一次開啟

SentriPet 會自動找出電腦上的 AI 工具，找到的每個 AI 就是一隻桌寵，並打聲招呼。要讀到用量，需要：

- **Claude**：Claude 桌面版（它會不定時記錄用量，新版大多在啟動時記錄；有用 Claude Code 時，之後的用量用 token 數即時推算），
  或開啟 設定 → AI 服務 →「連接 Claude Code 狀態列」，直接拿 Claude Code 提供的官方數字（Linux 只能用這個方式，見下面的說明）
- **Codex**：裝了 Codex 桌面版、VS Code 擴充或 `codex` 指令，並用 ChatGPT 帳號登入
- **Copilot**：用過一次 Copilot CLI（它會留下額度快取）

沒有偵測到的 AI 可以在 設定 → AI 服務 看到原因，或寫一個[外掛](#接上其他-ai外掛)接上。

### 操作

| 動作 | 效果 |
|---|---|
| 拖曳 | 移動（靠近螢幕邊緣會吸附），位置會記住 |
| 點一下 | 桌寵會回話 |
| 滑鼠停在上面 | 顯示詳細用量、重置時間、資料來源 |
| 右鍵 | 選單：換造型（每種造型旁邊標著心情，也可以交給命運隨機換）、額度利用率（直接顯示最近 8 期與這期的長條圖和數字；「產生這週的週報圖」；「查看完整報告…」）、大小、透明度、移到螢幕、語言、暫停提醒。不常動的開關（永遠在最上層、滑鼠穿透、會說話、提醒通知、催我用完週額度、開機自動啟動）在設定頁 |
| 雙擊 | 開啟設定 |
| 系統匣／選單列圖示 | 左鍵顯示／隱藏，右鍵選單（滑鼠穿透時從這裡關掉）。圖示裡的果凍高度 = 最低的剩餘額度；開啟「系統匣／選單列圖示顯示剩餘 %」後圖示直接是那個數字，顏色跟著變；AI 工作中會多一個藍點 |

### 設定頁

| 分區 | 可以做什麼 |
|---|---|
| 造型 | 看 8 種造型與自訂造型的即時預覽並切換；每天隨機換一個；打開／重新載入自訂造型資料夾 |
| 外觀 | 大小、不透明度、永遠在最上層、全螢幕時躲起來、滑鼠穿透、會說話、自訂台詞、省電模式、系統匣圖示顯示剩餘 %、只顯示在系統匣（桌面上不放桌寵） |
| AI 服務 | 每個 AI 偵測到什麼、目前讀到的數字；開關個別 AI；Codex 即時查詢頻率；Claude 每週重置時間、Claude Code 狀態列、「AI 做完或在等你時提醒」、即時推算；其他帳號 |
| 提醒 | 額度提醒通知、「催我用完週額度」、勿擾時段、提醒與緊急門檻 |
| 額度利用率 | 每個額度最近 8 期（週／月）用掉多少與平均；重置時跳通知總結；打開用量報告 |
| 成長與成就 | 開關養成、等級與經驗值、10 個成就與目前的進度 |
| 手機 | 給即將推出的手機 App（3.0）用的手機同步：預設關閉、全程加密、以 QR code 配對、同一個 Wi-Fi 時直接傳；打開「在外面也能看」後也經由加密中繼傳送，手機每次回到你的 Wi-Fi 就自動延長，最晚每 14 天一次（[運作方式與隱私](docs/phone-sync.zh-TW.md)） |
| 給其他程式用 | 輸出 `usage.json` 給腳本、給 OBS 用的本機網頁（[格式與選項](docs/usage-json.zh-TW.md)） |
| 一般 | 語言、開機自動啟動、開啟設定／記錄檔／程式資料夾 |

### 看懂畫面

- **大數字**固定顯示最短的額度（Claude、Codex 是 5 小時），不會在 5 小時和每週之間跳來跳去；每週額度看下面的小條。
  桌寵的表情跟著最吃緊的那個額度：額度多時開心、少時冒汗、用完就睡覺。
- 下面那行是重置倒數，會標明是哪個額度（`5h 2時11分後重置`）；5 小時還沒開始計時時，改顯示每週的重置時間。
- 數字前面有 **≈**（Windows 上顯示 **~**）表示是推算值：Claude 桌面版兩次紀錄之間，用 Claude Code 的 token 用量即時推算。
- 資料舊了（例如 Copilot CLI 很久沒用）會標「舊資料」。

### 「快用掉」提醒

每週／每月額度快重置、卻還剩不少時，桌寵會著急地催你把它用掉，不然就浪費了。畫面上不多加文字：
快過期的那條進度條會閃，桌寵的表情會變；詳細說明在滑鼠停上去的卡片裡。

| 距離重置 | 還剩 | 桌寵的反應 |
|---|---|---|
| 2 天內 | 30% 以上 | 進度條慢慢閃，眉毛上揚、偷瞄旁邊的鬧鐘，約每小時說一次 |
| 最後一天 | 10% 以上 | 進度條閃得更快，張大嘴冒汗，鬧鐘一響就嚇一跳，約每 25 分鐘說一次 |
| 最後 6 小時 | 5% 以上 | 進度條快閃，慌張發抖、鬧鐘狂響，約每 12 分鐘說一次 |

每升一級會跳一次通知（重開機也不會重複跳）。AI 正在工作時不會打擾你（桌寵會開心地看你用）；
5 小時額度用完時也先不催（反正用不了）。設定 → 提醒 →「催我用完週額度」可以關掉。

### 重置券

有些 AI 會不定期發放重置券，可以立刻把額度重置（例如 Codex 的「Full reset (Weekly + 5 hr)」，發放後一個月到期）。SentriPet 在懸停卡片上顯示剩幾張、
最早哪天到期，剩 3 天和最後一天各提醒一次，額度快用完時桌寵也會提醒你還有重置券可以用。SentriPet 只讀取，用券要在那個 AI 自己的介面操作。

- **Codex** 透過官方 `codex app-server` 提供重置券資料，會自動顯示。
- **其他 AI** 的官方資料（狀態列、快取、記錄檔、外掛的回應）只要出現重置券欄位，就用同樣的方式讀取，不必更新程式。在那之前，可以在設定頁的「重置券」區塊
  選 AI、填到期日，手動登記拿到的重置券。
- **報表**會標出每一家被提前重置的週額度，以及有沒有用掉重置券；手動登記的重置券會在提前重置時自動扣掉最早到期的那張。

### 「AI 做完或在等你」（Claude Code、Codex）

開啟 設定 → AI 服務 →「AI 做完或在等你時提醒」後，Claude Code 做完較長的任務（超過 30 秒，平常一問一答不會吵你）、
要你確認或在等你回覆時，還有 Codex 每回合做完時，那隻桌寵會跳起來告訴你。「同時跳通知」會再加一則通知。
會修改哪些設定見「常見問題」。

### 用完預測、額度利用率週報、勿擾時段

- **用完預測**：額度正在使用時，懸停卡片會顯示照最近一小時的速度（每週額度看最近六小時）大約幾點用完（重置前用不完就不顯示）；
  剩 45 分鐘時桌寵會提醒一次。
- **額度利用率週報**：每週／每月額度重置時，桌寵會說這一期用掉多少（「用掉 82%，只浪費一點點！」）；
  設定 →「額度利用率」可以看每個額度最近 8 期的長條圖與平均。
- **勿擾時段**：設定 → 提醒（例如 22:00–08:00、可選星期幾），或右鍵選單「暫停提醒 1 小時」。
  這段時間不跳通知、桌寵不主動說話，點牠還是會回應。

### 用量報告與週報圖

右鍵選單 → 額度利用率 →「查看完整報告…」（或 設定 → 額度利用率 →「打開用量報告」）會開一個視窗：

- **額度利用率**：每個週／月額度過去幾期與這一期的長條圖。
- **每天用了多少 token**：最近 7 或 30 天，來自 Claude Code 與 Codex 的本機紀錄（輸入、輸出、快取讀寫合計；只讀數字、模型和資料夾名稱，
  不讀對話內容），依 AI 分色堆疊。
- **專案排行**與**模型**：同一段期間。
- **API 等值費用**：token 數乘上官方 API 價格（價格表附查詢日期與來源，內建在程式裡；設定資料夾放一份 `prices.json` 就會改用它）。
  只是比較用：訂閱方案和 API 的計價方式不同；價格表上沒有的模型會列出來，不會亂猜。

「產生這週的週報圖」會存一張 1200 × 675 的 PNG 到「圖片／SentriPet」：這週的 token 數、API 等值費用、最常用的模型、
額度利用率和小圖表，再加上你的桌寵，可以直接貼到社群。

### 系統匣、腳本、直播

- **系統匣直接顯示數字**：設定 → 外觀 →「系統匣／選單列圖示顯示剩餘 %」，圖示就是最低的剩餘 %，顏色綠／黃／紅。
  「只顯示在系統匣／選單列」會把桌寵從桌面收起來，要看時點一下圖示。
- **usage.json**：設定 → 給其他程式用 →「輸出 usage.json」，會在設定資料夾持續更新每個 AI 的剩餘 %、重置時間、是否正在工作；
  有版本號，之後改格式也不會弄壞你的腳本。
- **OBS**：「直播畫面（OBS）」會在 `http://127.0.0.1:47291/` 提供透明背景的網頁，加到 OBS 的「瀏覽器來源」就有用量條，
  網址加上 `?view=pet` 則顯示桌寵。只有這台電腦連得到。

`usage.json` 的格式、網頁的選項與腳本範例見 [docs/usage-json.zh-TW.md](docs/usage-json.zh-TW.md)。

### 多帳號

同時有公司和個人帳號時，設定 → AI 服務 →「其他帳號」可以加上另一個帳號的資料夾：Claude Code 的 `CLAUDE_CONFIG_DIR`
或 Codex 的 `CODEX_HOME`。每個資料夾會是一隻獨立的桌寵，名稱和顏色可以自己選。

- **Codex**：SentriPet 啟動官方 `codex app-server` 時把 `CODEX_HOME` 設成那個資料夾，由 Codex 回答那個資料夾登入的帳號用量，
  並讀那個資料夾的對話紀錄。
- **Claude Code**：Claude 桌面版只記錄登入的那個帳號，所以其他帳號的數字來自它的狀態列：在那張帳號卡片上開啟
  「連接這個帳號的 Claude Code 狀態列」（和預設帳號一樣修改那個資料夾的 `settings.json`，原本的狀態列照常顯示，關掉時還原）。
- 一樣不讀任何登入資料。用量報告和「AI 做完或在等你」目前只涵蓋預設的帳號。

另一種常見的情況是兩個帳號共用同一個資料夾：Claude 桌面版（含 Code 分頁）登入私人帳號，終端機的 `claude` 登入工作帳號，
兩者的對話紀錄都寫在 `~/.claude`。這時若不加區分，桌寵會把終端機狀態列的官方數字套到桌面版的用量上，推算時也會把兩個帳號的 token 加在一起，
兩邊都不準確。Claude Code 在每一筆對話紀錄中都會註明來源（桌面版、終端機、SDK 或 VS Code），因此 2.7 版在設定頁「AI 服務」加入
「終端機是另一個 Claude 帳號」：開啟後分成兩隻桌寵，「Claude」只計算桌面版的用量與對話，「Claude CLI」則採用終端機狀態列的官方數字，
「正在工作」與「AI 做完或在等你」也依對話的來源交給對應的那一隻。「Claude CLI」需要同時開啟「連接 Claude Code 狀態列」，
並在終端機用 `claude` 問過一句話後才會出現數字。

### 自訂造型

用圖片和 `theme.json` 做自己的造型：每個 AI 一張卡片，放上圖片（依心情各一張：額度很多、擔心、快沒了、睡著、工作中……）、
文字、進度條、圓環和方塊。設定 → 造型 → 自訂造型 →「打開造型資料夾」會打開 `themes` 資料夾，裡面附一個範例「小雲朵」；
複製一份、換掉圖片和數字，按「重新載入」，就會出現在「換造型」。2.5 起造型還可以依心情換文字、附上自己的台詞
（`theme.json` 旁邊放一個 `lines.json`），換上造型時桌寵就會說——範例的小雲朵會聊天氣。2.6 起的「編輯狀態圖片」把造型資料夾當成圖庫，
把圖拖到某個狀態（工作中、AI 做完了、催你快用、額度很多、用完了……）上，或從檔案總管拖進來，桌寵就會立刻換上，不必改 JSON。
2.7 起 GIF 動畫也會在桌寵與編輯器裡循環播放，播放速度可以依圖片或狀態分別調整。造型只有資料（不執行任何東西），可以把資料夾壓縮起來分享；寫錯的地方會列在設定頁，不會當掉。格式見 [docs/custom-themes.zh-TW.md](docs/custom-themes.zh-TW.md)。

### 用拖曳替狀態換圖（狀態圖片編輯器）

自訂造型的桌寵會隨狀態換圖：AI 正在工作、剛做完一件事、額度充足或即將用完時，各自顯示不同的圖片或動畫。過去更換這些圖必須手動修改 `theme.json`，
對不熟悉 JSON 的使用者並不友善。因此 2.6 版加入「狀態圖片編輯器」，在設定頁「造型」分區的「自訂造型」一列按下「編輯狀態圖片」即可開啟；
若電腦上還沒有任何自訂造型，程式會先放入範例造型「小雲朵」供練習。

<p align="center"><img src="docs/images/state-editor.png" alt="狀態圖片編輯器：左邊是造型資料夾的圖庫，右邊是各種狀態" width="640"></p>

如上圖所示，視窗左側是「圖庫」，列出造型資料夾裡的每一張圖片，子資料夾各自成為一個分類，例如一個角色資料夾底下可以再依動作分組；
右側是全部的狀態，依優先順序由上往下排列，最先符合條件的狀態會被採用。更換的方式有三種，效果相同：把左側的圖片直接拖到右側的某個狀態上；
先點一下圖片，再點一下要套用的狀態；或者從檔案總管把圖片檔拖進視窗，程式會先把它複製到造型資料夾，再放進對應的狀態。
每次更換都會立即儲存，正在使用這個造型時，桌面上的桌寵也會馬上換成新的圖；想回到作者原本的設定，按該狀態旁的「還原」即可。

選擇的結果存放在造型資料夾的 `states.json`，作者撰寫的 `theme.json` 不會被改動，因此同一個造型可以附上一整批圖片，讓每個人挑選自己喜歡的組合，
分享時也能自行決定是否附上自己的選擇。各狀態出現的時機如下表，其中「AI 做完了」與「催你快用」是選填的狀態：造型沒有為它們準備圖片時，
桌寵會照工作中或心情顯示，不受影響。

| 狀態（由上往下，先符合的先用） | 什麼時候出現 |
|---|---|
| AI 做完了 | Claude Code 或 Codex 做完一件比較久的事之後 30 秒（需開啟「AI 做完或在等你時提醒」） |
| 正在工作 | AI 正在回覆 |
| 催你快用 | 每週或每月額度快重置卻還剩不少，時機與上面的「快用掉」提醒相同 |
| 額度很多、還不錯、有點擔心、快沒了 | 剩 60% 以上、30～60%、12～30%、不到 12% |
| 用完了 | 額度用完 |
| 沒資料 | 讀不到用量 |

綜上所述，換圖只需要拖曳，不必再編輯任何檔案；`states.json` 的格式與規則寫在 [docs/custom-themes.zh-TW.md](docs/custom-themes.zh-TW.md#用拖曳選圖片狀態圖片編輯器)。

### 養成與成就

把額度用好，桌寵就會成長。每一期週／月額度結束時會得到經驗值：用到 90% 以上**而且沒有在重置前很久就用完**最多；
太早用完（卡了一整天）拿到的比用到 70～90% 還少，所以重點是有計畫地用，不是用越多越好。每天打開桌寵也會加一點，
另外還有 10 個成就（「精準規劃」、連續 4 期用到 80% 以上的「不浪費」、「重新振作」、「天天見」……）。

等級會顯示在懸停卡片上；果凍桌寵會依等級戴上蝴蝶結（Lv 2）、星星徽章（4）、小花（6）、皇冠（8）和金色光芒（10）。
設定 →「成長與成就」可以看經驗值和每個成就，也可以在那裡關掉。第一次開啟 2.4 時，週報裡已經有的紀錄也會算進去。

### 自訂台詞

設定 → 外觀 → 自訂台詞 →「開啟台詞檔」會在設定資料夾建立 `lines.json`：點桌寵、額度快用完、Claude Code 做完時……
桌寵要說什麼都可以自己寫，依語言分組，記號和內建台詞一樣（`{name}`、`{pct}`、`{reset}`……）。沒寫到的事件沿用內建台詞，
`"mix": true` 會兩種混著說。記號打錯的那一句會被略過，設定頁會說是哪一句。事件與記號見 [docs/custom-lines.zh-TW.md](docs/custom-lines.zh-TW.md)。

### 語言

支援 **繁體中文、简体中文、English、日本語、한국어**。預設「自動」＝跟隨系統的顯示語言
（繁中地區用繁體、中國／新加坡用簡體、日文、韓文，其他語言用英文）。

- 切換：右鍵選單 → **語言 · Language**，或 設定 → 一般 → 語言。立即生效，不用重開。
- 選單、設定頁、詳情卡、桌寵說的話、造型名稱、通知都會換成該語言，字型也會跟著換。
- 設定 → Claude 每週重置時間 可以用任何一種語言填：`週四 23:00`、`周四 23:00`、`Thu 23:00`、`木曜日 23:00`、`목요일 23:00`。

想新增或修正翻譯：程式裡的繁體中文就是原文，翻譯放在 `src/Lang/<語言>.json`（`"原文": "翻譯"`，
`{0}`、`{name}` 這類記號要保留）。自動測試會檢查每一句都有翻譯、記號一致。

## 常見問題

**沒有偵測到 Claude／Claude 顯示「找不到用量紀錄」**
開啟 Claude 桌面版就會開始記錄。Linux 沒有 Claude 桌面版：請開啟「連接 Claude Code 狀態列」（見下一題）。

**「連接 Claude Code 狀態列」是什麼？**
Claude Code 每次回覆後，會把官方的用量與重置時間交給它的「狀態列指令」。開啟這個選項後，SentriPet 會在
`~/.claude/settings.json` 把自己設成狀態列指令（修改前會備份成 `settings.json.sentripet-backup`），記下官方數字：

- Linux 上靠它才讀得到 Claude 用量；Windows／macOS 上重置時間會變成官方的（不再是推算值）。
- 你原本的狀態列照常顯示（SentriPet 會代為執行原本的指令）；沒有的話，狀態列會顯示剩餘額度。關掉選項就會原封不動還原。
- 數字只在使用 Claude Code 時更新；只在 claude.ai 網頁、手機或桌面版聊天的用量，要等下次用 Claude Code 才會反映出來。
- 需要 Pro 或 Max 訂閱（用 API 金鑰時 Claude Code 不會提供這些數字）。

**「AI 做完或在等你時提醒」會改哪些設定？**
會在 `~/.claude/settings.json` 把 SentriPet 加成 hook（`Stop`，以及要你確認、在等你輸入時的 `Notification`），
並在 `~/.codex/config.toml` 設成 `notify` 程式（有裝哪一個就改哪一個）。修改前都會先備份（`….sentripet-backup`）；
你原本的 hooks 會保留，原本就有的 `notify` 程式也照常執行（SentriPet 會用同樣的輸入代為執行）。關掉選項就會還原。
hook 不會印出任何東西，也一定讓 Claude Code 照常繼續。

**Claude 的重置時間和官網差一點**
Claude 桌面版的紀錄裡沒有重置時間，是用歷史紀錄推算的。開啟「連接 Claude Code 狀態列」就會用官方的時間；
或到 設定 → AI 服務 → Claude 每週重置時間，照 Claude「設定 → 用量」頁面寫的時間填一次（例如 `週四 23:00`）。

**換了 Claude 方案（例如 Pro 換成 Max）**
百分比本身一律來自 Claude（桌面版的紀錄或 Claude Code 狀態列），換方案後顯示的就是新方案的數字。只有兩筆紀錄之間的推算，需要知道多少 token 等於 1 個百分點，
這個換算比例由 SentriPet 用你自己最近 8 天的紀錄校準。某個時間點之後的紀錄若和之前相差超過 2 倍（換了方案，或 Claude 調整了額度），就只採用之後的紀錄，
所以桌面版再記錄一兩次，推算就會跟上新方案；接上 Claude Code 狀態列時，用幾次 Claude Code 就會跟上。各模型的 token 依 API 價格加權，
但以桌面版紀錄實測過的為準：同樣的 token 數，Fable 5.2 算 Opus 5.5 的 3.5 倍、Mythos 5.2 算 3 倍（API 價格只有 2 倍）。5 小時從第一個請求
所在的 10 分鐘起算，和 Claude 官方的重置時間一致；滑鼠移到桌寵上，說明會寫出推算和最近幾筆官方紀錄平均相差多少。

**在 claude.ai 網頁或手機上聊天，數字沒有馬上變**
那部分只能等 Claude 桌面版下一次記錄用量（新版大多在啟動時記錄，重開 Claude 桌面版就會更新）。

**桌寵擋到要點的東西**
設定 → 外觀 開「滑鼠穿透」，點擊會直接穿過桌寵；要關掉請在系統匣圖示按右鍵。也可以調小一點或移到別的螢幕。

**全螢幕時桌寵不見了**
這是「全螢幕時自動躲起來」（Windows、Linux），離開全螢幕就會回來；不想要可以在 設定 → 外觀 關掉。
macOS 的全螢幕 App 會在自己的桌面空間裡，桌寵本來就不會出現在那裡。

**不小心藏起來了**
點系統匣圖示，或再開一次程式（已經在執行時會把桌寵叫回來）。

**macOS 說「無法打開，因為無法確認開發者」**
見上面 macOS 安裝第 2 步，或改用 Homebrew 安裝。

**Windows 出現「Windows 已保護您的電腦」**
程式沒有數位簽章，按「其他資訊」→「仍要執行」。用 Scoop 安裝不會出現這個畫面。

## 資料從哪裡來（全部在本機，不讀、不傳任何登入憑證）

用量資料全部在本機讀取，SentriPet 不讀取、也不傳送任何登入憑證。程式本身的對外連線只有每天向 GitHub 查詢一次最新的版本號，
以及下載認得的 AI 工具清單，兩者都不附帶任何用量資料，並可在設定中關閉。只有在你打開「手機同步」（預設關閉）時，
SentriPet 才會交出用量數字：加密後的快照，不含電子郵件、路徑與對話內容，只有配對的手機解得開（[詳細說明](docs/phone-sync.zh-TW.md)）。
再打開「在外面也能看」時，同一份加密快照與「做完、等你回應」的通知會經過只看得到密文的中繼；手機超過 14 天沒有回到你的 Wi-Fi，中繼就會刪除全部資料。

| AI | 來源 | 更新頻率 |
|---|---|---|
| Claude | Claude 桌面版自己記錄的 `plan-usage-history.json`（和「設定 → 用量」同一份數字），加上 Claude Code 本機對話紀錄裡的 token 數（只讀數字，不讀內容）；開啟「連接 Claude Code 狀態列」時，另外使用 Claude Code 交給狀態列的官方用量與重置時間 | 桌面版不定時寫一次（以前約每 15 分鐘，新版大多在啟動時）；之後用 Claude Code 的 token 用量即時推算（比例用你自己最近 8 天的紀錄自動校準，各模型的 token 依 API 價格加權，Fable 5.2 與 Mythos 5.2 依紀錄實測的比例；換方案之後只採用換方案以後的紀錄；桌面版沒有相隔夠近的紀錄時，5 小時的比例由每週的比例換算；沒有新紀錄時沿用上次的校準。在開發環境，11 月中以來的 20 筆紀錄，推算和下一筆官方紀錄平均相差 0.8 個百分點）；狀態列在 Claude Code 每次回覆後更新 |
| Codex | 官方 `codex app-server` 的 `account/rateLimits/read`，加上 `~/.codex/sessions` 對話紀錄裡的 rate_limits | 預設每 5 分鐘即時查詢一次；用 Codex 時本機紀錄會即時更新 |
| Copilot | Copilot CLI 的額度快取 | 用 Copilot CLI 時才會更新 |
| Grok Build | Grok Build 每次向 xAI 查詢額度後寫進自己記錄檔（`~/.grok/logs/unified.jsonl`）的結果：每週或每月額度池用掉的比例、這一期的結束時間、方案 | 用 Grok Build 時才會更新 |
| Ollama | 本機 `http://127.0.0.1:11434`（沒有額度，只顯示載入中的模型） | 30 秒 |
| agy（Antigravity CLI） | 打開「連接 agy 狀態列」後，agy 交給狀態列的官方額度（只保留剩餘比例與重置時間） | agy 每次更新狀態列時 |
| 其他 | Gemini 桌面版、Gemini CLI、Cursor、Windsurf、LM Studio… 會被偵測到並列在設定裡，可以用外掛接上用量；Gemini 桌面版的額度只存在 Google 的伺服器上，本機沒有紀錄 | — |

方案名稱也來自上述來源（Codex、Copilot、agy、Grok Build）。Claude 的方案只讀 Claude Code 自己的 `~/.claude.json` 裡 `organizationType` 與
`organizationRateLimitTier` 兩個欄位（顯示成 `Max 5x`、`Pro` 等）；這個檔案沒有登入權杖，其他欄位也不會使用。桌面版和終端機是不同帳號時，
這個檔案屬於終端機的帳號，所以方案顯示在「Claude CLI」桌寵上。

## 之後出現的 AI 工具

SentriPet 依一份 AI 工具清單（`src/Core/catalog.json`）辨識電腦上的工具。這份清單隨程式附上，自 2.8 版起也會在每天檢查新版本時一併從 GitHub 更新，
因此新加入清單的工具不必等到發佈新版本就能被認出。清單只含資料，包括名稱、代表色、要尋找的資料夾，以及要在 PATH 中查找的指令名稱，
程式不會執行其中任何內容；每一項在採用前都會依規則檢查，不符合規則的項目會被略過，以免一筆錯誤影響整份清單。

對於會把額度交給狀態列指令的工具，例如 Claude Code 與 agy，同一份清單也能讓它們擁有自己的桌寵：使用者在設定中開啟後，SentriPet 會把自己加為該工具的狀態列指令，
工具原本的狀態列照常顯示，SentriPet 則從收到的狀態資料中找出各額度的剩餘比例與重置時間，因此新的工具多半不必另外撰寫程式即可接上。
至於像 Gemini 桌面版這類只在伺服器上保存額度、本機沒有任何紀錄的工具，目前無法讀取額度，仍可透過下一節的外掛自行接上其他來源。

## 接上其他 AI（外掛）

在設定資料夾的 `providers` 裡放一個 JSON 設定檔就能新增一隻桌寵，
支援「執行一支程式印出 JSON」、「呼叫 HTTP API」、「讀取 JSON 檔」三種方式。
說明與範例：[`examples/providers/README.md`](examples/providers/README.md)（設定 → AI 服務 → 開啟外掛資料夾，會自動複製範例過去）。

## 開發

SentriPet 用 C#（.NET 10）與 [Avalonia](https://avaloniaui.net/) 寫成，一份程式碼在 Windows、macOS、Linux 上執行。
2.0 以前的 Windows 專用版本（WPF）在 git 標籤 `v1.4.0`。

```
src/Core、src/Providers   用量模型、各 AI 的資料來源、提醒、翻譯（不含任何畫面程式）
src/Lang                   翻譯檔
src/Tests                  核心測試
xplat/SentriPet.Desktop    桌寵本體：8 種造型、詳情卡、設定頁、系統匣、各系統整合（Integration.cs）
xplat/SentriPet.Tests      核心測試的執行程式
```

需要 [.NET 10 SDK](https://dotnet.microsoft.com/download)：

```
dotnet build SentriPet.slnx -c Release
dotnet run -c Release --project xplat/SentriPet.Desktop            執行
dotnet run -c Release --project xplat/SentriPet.Desktop -- --dev   獨立的設定檔，不碰開機啟動
xplat/package.sh win-x64                                           打包（osx-arm64、osx-x64、linux-x64 也可以）
```

- 新增造型：在 `xplat/SentriPet.Desktop/Themes` 新增一個繼承 `Theme` 的類別，並加到 `ThemeCatalog.All`。
- 新增內建 AI：在 `src/Providers` 新增一個繼承 `Provider` 的類別，並加到 `ProviderRegistry`。
- `--lang en`：指定語言（`zh-TW`、`zh-CN`、`en`、`ja`、`ko`）；`--dev --show-detail claude`：強制顯示某隻的詳情卡 45 秒。
- `--snapshot 資料夾`：用範例資料把所有造型、詳情卡、泡泡、設定頁畫成 PNG（不需要螢幕）。
- `--demo 檔案.gif --lang zh-TW`：產生 README 上的示範動畫（`docs/images/demo*.gif`）。
- `--probe 檔案`：輸出偵測與用量報告；`--dev --perf-test 檔案`：量測每種造型的 CPU。

### 自動測試、CI 與發佈

| 測試 | 內容 | 數量 |
|---|---|---|
| `xplat/SentriPet.Tests` | 核心、每個資料來源（範例檔與本機假伺服器，不碰真實資料）、提醒、勿擾時段、用完預測、週報、token 帳本、API 價格、usage.json 與本機網頁伺服器、自訂台詞、養成與成就、自訂造型格式、多帳號、翻譯、Claude Code 狀態列與 hooks、Codex notify | 692 項 |
| `SentriPet --selftest 報告.txt` | 8 種造型、果凍的表情、詳情卡與擺放位置、泡泡、選單、設定頁、用量報告、週報圖、系統匣圖示、OBS 用的桌寵畫面、果凍的升級配件、自訂造型（範例與壞掉的造型）、語言、開機啟動、通知、單一執行、示範動畫、縮放繪製、hook 指令 | 135 項 |
| `SentriPet --dev --smoke-test 報告.txt` | 真的開啟程式 15 秒：視窗有出來、在螢幕內、第一次在右下角、有在動畫、系統匣、OBS 網頁真的用 HTTP 回應、沒有錯誤 | 9 項 |

每次推送，[CI](https://github.com/daven55663/SentriPet-AI/actions/workflows/ci.yml) 會在 Windows、macOS、Linux 上編譯、跑全部測試
（Linux 用虛擬螢幕真的開一次程式）、畫出所有造型的截圖，並打包各系統的安裝檔（在該次執行的 Artifacts）。
推送 `v*` 標籤時，[Release](.github/workflows/release.yml) 流程會在各系統打包、讓每個安裝檔先跑一次自我測試，全部通過才發佈；
發佈後自動更新 Scoop、Homebrew、winget 的安裝設定（`bucket/`、`Casks/`、`packaging/winget/`），
再用 Scoop 和 Homebrew 實際安裝一次、跑自我測試（[Package managers](.github/workflows/packages.yml)）。
開發紀錄見 [docs/DEVLOG.md](docs/DEVLOG.md)，開發與測試用的電腦和工具見 [docs/environment.zh-TW.md](docs/environment.zh-TW.md)。

## 檔案位置

| | Windows | macOS | Linux |
|---|---|---|---|
| 程式 | `%LOCALAPPDATA%\Programs\SentriPet\` | `/Applications/SentriPet.app` | `~/.local/share/sentripet/` |
| 設定與記錄檔 | `%APPDATA%\SentriPet\` | `~/Library/Application Support/SentriPet/` | `~/.config/SentriPet/` |
| 外掛 | `%APPDATA%\SentriPet\providers\` | `~/Library/Application Support/SentriPet/providers/` | `~/.config/SentriPet/providers/` |
| 自訂造型 | `%APPDATA%\SentriPet\themes\` | `~/Library/Application Support/SentriPet/themes/` | `~/.config/SentriPet/themes/` |
| 開機啟動 | 登錄檔 `HKCU\…\Run` 的 `SentriPet` | `~/Library/LaunchAgents/com.sentripet.app.plist` | `~/.config/autostart/sentripet.desktop` |
| 選單捷徑 | 開始選單的 `SentriPet` | — | `~/.local/share/applications/sentripet.desktop` |

設定檔是 `settings.json`，記錄檔是 `logs/app.log`；開啟「輸出 usage.json」時還有 `usage.json`，自訂台詞是 `lines.json`，額度利用率與養成紀錄是 `report.json`、`progress.json`。週報圖存在「圖片／SentriPet」。1.0 版叫「AI 用量桌寵」，資料在 `%APPDATA%\AIUsagePet`；升級時會自動把設定搬過來。

## 下一版預告：3.0 手機版

3.0 會把額度帶到 iPhone 與 Android：主畫面與鎖定畫面的小工具不必打開 App 就能看到剩下的額度與重置倒數，
iPhone 的動態島會顯示 5 小時額度的倒數，Claude Code 或 Codex 做完時手機也會收到通知。資料仍由電腦上的 SentriPet 產生，
加密後送到手機：同一個 Wi-Fi 時直接傳，在外面時經過只看得到密文的中繼；手機同步預設關閉，要你自己開啟才會傳送。
各階段的內容與進度見 [3.0 開發路線圖](https://github.com/daven55663/SentriPet-AI/issues/47)，有想法歡迎到那裡留言。

Android 與 iPhone App 已能在模擬器上使用（[進度報告](https://daven55663.github.io/SentriPet-AI/zh-TW/changelog/#phone-progress)）。
要裝到真的手機上，剩下的項目需要費用，列在 [#56](https://github.com/daven55663/SentriPet-AI/issues/56)；到那裡按 👍 或留言，讓我們知道手機版值得完成。

## 支持開發

SentriPet 免費開源，由一個人開發與維護。覺得好用的話，可以透過 [PayPal](https://www.paypal.com/paypalme/OUTIEN) 斗內支持開發；這是自願贊助，
不提供任何商品或服務。台灣的 PayPal 帳號之間無法互相付款，台灣的朋友也可以在 GitHub 按星星，或把 SentriPet 分享給用得到的人，
一樣是很大的支持。

## 授權

[GPL-3.0-or-later](LICENSE) © 2026 歐育典

可以自由使用、修改與散布，也可以用於商業用途，但散布出去的程式（不論有沒有修改）必須維持相同授權，並附上完整的原始碼。
2.8.0 以前的版本以 MIT 授權發佈，仍適用 MIT。
