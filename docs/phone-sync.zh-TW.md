# 手機同步：運作方式

[English](phone-sync.md) | **繁體中文**

SentriPet 3.0 會把額度帶到 iPhone 與 Android 的小工具（[開發路線圖](https://github.com/daven55663/SentriPet-AI/issues/47)）。
手機本身讀不到用量，資料都在電腦上，所以由桌面版把加密後的「用量快照」傳給手機。本文說明傳送哪些資料、如何加密與傳送，
供想自行檢查的人參考，手機 App 也依照這份文件實作。手機 App 仍在開發中，桌面版這一端已經完成，位於設定頁的「手機」區塊。

## 隱私

- **預設關閉。** 在設定頁的「手機」區塊打開「手機同步」之前，不會傳送任何資料。
- **會傳送的資料**：每個 AI 的代號、名稱、顏色與方案；各額度的剩餘 %、重置時間，以及數字是否為推算值；重置券的張數與最早到期日；
  Claude Code 或 Codex 做完、開始等你回覆的時間（最近 10 筆，最多一小時內）；這台電腦在區域網路上的位址。
- **絕不傳送的資料**：電子郵件、資料夾路徑與專案名稱、對話內容與標題、錯誤訊息，以及登入憑證（SentriPet 本來就不讀取登入憑證）。
- **只有你的手機看得懂。** 所有內容都用一把金鑰加密，只有這台電腦和掃過它 QR code 的手機持有這把金鑰。金鑰存在設定資料夾的
  `phone.json`，不放在 `settings.json`。
- **傳送的路徑**：「同一個 Wi-Fi 時直接傳」由手機直接向電腦拿資料，中間不經過任何伺服器；另外打開「在外面也能看」時，
  資料才會經過[加密中繼](#在外面時加密中繼)，中繼只拿得到密文。預設使用 SentriPet 的中繼，也可以自行架設。
- **在外面查看，每 14 天要回到同一個 Wi-Fi 一次。** 手機只有在電腦的 Wi-Fi 下才拿得到中繼用的金鑰，
  有效期限是最後一次連到後的 14 天。
- **解除配對**：在「解除所有手機的配對」按下「換新金鑰」會換掉金鑰，並刪除中繼上的所有資料，之前配對的手機就收不到任何資料。

## 配對連結（QR code 的內容）

```
sentripet://pair?v=1&s=<配對金鑰>&n=<電腦名稱>&l=<主機:連接埠>,<主機:連接埠>
```

| 參數 | 意義 |
|---|---|
| `v` | 連結版本，目前為 `1` |
| `s` | 配對金鑰：32 個隨機位元組，以不補 `=` 的 base64url 表示 |
| `n` | 這台電腦的名稱（百分比編碼），讓手機分辨不同電腦；可能沒有 |
| `l` | 手機在區域網路上找到電腦的位址，以逗號分隔的 `IPv4:連接埠`；「同一個 Wi-Fi 時直接傳」關閉時沒有這個參數 |

之後的版本可能增加參數，App 遇到不認得的參數時略過即可。中繼的位址不放在連結裡，而是附在快照中。

## 金鑰

配對金鑰以 HKDF-SHA256（RFC 5869，salt 為空）推導出下表的三個值，由其中任何一個值都推不回配對金鑰，也推不出另外兩個值。

| 值 | `info`（ASCII） | 長度 | 表示方式 |
|---|---|---|---|
| 加密金鑰 | `SentriPet phone v1 key` | 32 位元組 | 不對外顯示（AES-256-GCM 的金鑰） |
| 頻道 | `SentriPet phone v1 channel` | 16 位元組 | 小寫十六進位，保留未用；中繼使用的是[遠端通行證](#遠端通行證與-14-天的更新)推導出的頻道 |
| 權杖 | `SentriPet phone v1 token` | 32 位元組 | 不補 `=` 的 base64url，手機出示它才能取得快照 |

## 加密後的訊息

```
0x01 ‖ nonce（12 位元組）‖ 密文 ‖ tag（16 位元組）
```

加密採用 AES-256-GCM，nonce 為隨機的 96 位元，第一個位元組（`0x01`，格式版本）作為附加驗證資料。去掉第一個位元組後，
其餘部分與 CryptoKit 的 `AES.GCM.SealedBox(combined:)` 完全相同；Android 以 `Cipher("AES/GCM/NoPadding")` 搭配
`GCMParameterSpec(128, nonce)` 與 `updateAAD(byteArrayOf(1))` 即可解開。解不開的訊息（金鑰不同、途中被修改、版本不同）一律捨棄。
明文是以 UTF-8 編碼的快照 JSON。

## 同一個 Wi-Fi 時

```
GET /sentripet/v1/snapshot HTTP/1.1
Authorization: Bearer <權杖>
```

這個請求送到連接埠 47292（可在 `settings.json` 的 `phonePort` 修改）。權杖正確時回應 `200` 與加密後的訊息
（`application/octet-stream`），沒有權杖或權杖錯誤時回應 `401`（表示要重新配對），剛啟動、還沒有快照時回應 `503`。
只有在「手機同步」與「同一個 Wi-Fi 時直接傳」都開啟時，電腦才提供這項服務。手機先試配對連結裡的位址，
快照裡也附有電腦目前的位址（`lan`），所以電腦換了位址，手機下次就會跟著更新。

## 在外面時：加密中繼

在設定頁的「手機」區塊打開「在外面也能看」後，電腦也會把加密後的快照放到網路上的中繼，手機用行動網路時同樣能更新；
Claude Code 或 Codex 做完、開始等你回覆時，電腦也經由中繼送出推播通知。中繼是一個開放原始碼的小程式（[`relay/`](../relay)，
在 Cloudflare Workers 上執行），預設使用 SentriPet 的中繼，任何人也可以自行架設，再把位址填到電腦的設定裡。

### 遠端通行證與 14 天的更新

中繼永遠拿不到配對金鑰。電腦另外產生一張「遠端通行證」（32 個隨機位元組），只放在同一個 Wi-Fi 下取得的快照裡交給手機
（欄位 `remote`），中繼上的那份快照不會含有它。手機連得到電腦所在的 Wi-Fi，就代表這支手機在你身邊，因此通行證的期限如下：

- 手機每次在同一個 Wi-Fi 下取得快照，通行證就在電腦、中繼與手機三處同時延長為 **14 天**。人在家時 App 或背景更新會自動完成，不需要任何操作。
- 手機超過 14 天沒有連上電腦的 Wi-Fi，人在外面時就收不到數字與通知，直到回到同一個 Wi-Fi 一次為止；到期前兩天手機會先提醒。
- 通行證到期時，即使電腦已經關機，中繼也會自行刪除這張通行證的所有資料；「解除所有手機的配對」與關閉「在外面也能看」則立即刪除。

通行證以 HKDF-SHA256（salt 為空）推導出下表的四個值，做法與上方的金鑰相同。

| 值 | `info`（ASCII） | 長度 | 表示方式 |
|---|---|---|---|
| 中繼金鑰 | `SentriPet relay v1 key` | 32 位元組 | 不對外顯示（中繼上的快照與推播內容所用的 AES-256-GCM 金鑰） |
| 中繼頻道 | `SentriPet relay v1 channel` | 16 位元組 | 小寫十六進位，是中繼辨識這張通行證的名稱 |
| 讀取權杖 | `SentriPet relay v1 read` | 32 位元組 | 不補 `=` 的 base64url，由手機出示 |
| 寫入權杖 | `SentriPet relay v1 write` | 32 位元組 | 不補 `=` 的 base64url，由電腦出示 |

中繼只保存兩個權杖的 SHA-256 雜湊值（取自第一次上傳）與加密後的訊息，加密方式與[加密後的訊息](#加密後的訊息)相同，改用中繼金鑰。

### 中繼的請求

所有路徑都以 `/v1/c/<中繼頻道>` 開頭，權杖放在 `Authorization: Bearer <權杖>`。

| 請求 | 發送者 | 內容 | 回應 |
|---|---|---|---|
| `PUT /snapshot` | 電腦 | 加密後的快照（最多 64 KiB），並附上 `X-SentriPet-Read: <讀取權杖文字（ASCII）的 SHA-256，十六進位>` 與 `X-SentriPet-Expires: <Unix 秒數>`（最多 14 天後） | `204`；`401` 權杖錯誤；`413` 太大；`429` 太頻繁（每 20 秒一次，見 `Retry-After`） |
| `GET /snapshot` | 手機 | 無 | `200` 加密後的快照；`404` 還沒有；`401`；`410` 通行證已到期（回到同一個 Wi-Fi 一次即可） |
| `POST /notify` | 電腦 | 加密後的通知（最多 4 KiB），並附上 `X-SentriPet-Kind: done`、`waiting` 或 `permission` | `202`，並以 `X-SentriPet-Devices` 告知送給了幾支手機；`429` |
| `PUT /devices/<id>` | 手機 | `{"platform": "apns", "token": "<推播權杖>", "kinds": ["done", "waiting", "permission"]}`；平台為 `apns`、`apns-dev`（開發版）或 `fcm` | `204`；`501` 這個中繼無法傳送到該平台 |
| `DELETE /devices/<id>` | 手機 | 無 | `204` |
| `DELETE`（整個頻道） | 電腦 | 無 | `204`，這張通行證的所有資料都已刪除 |

`<id>` 是手機第一次產生後沿用的隨機代號（16 位元組，十六進位），一張通行證最多登記 5 支手機。電腦在數字改變時上傳
（最多每分鐘一次），數字沒變也至少每 10 分鐘上傳一次，而且只在通行證有效期間上傳。

### 推播通知

通知的明文是一個小型 JSON 物件：

```json
{ "provider": "claude", "name": "Claude", "kind": "done", "at": "2026-12-02T07:59:00Z", "seconds": 61 }
```

中繼把加密後的內容原封不動交給 Apple 推播服務（APNs）或 Firebase 雲端訊息（FCM）（欄位 `sp`，base64url），由手機解密後
以手機的語言寫成通知文字。iPhone 由通知服務擴充（Notification Service Extension）在通知顯示前完成這一步；無法解密時
（例如通行證已到期），改為顯示一則不含細節的「SentriPet」通知。

中繼看得到的只有頻道名稱、上傳與通知的時間和大小、每則通知的種類（以便只送給選擇接收該種類的手機），以及手機的推播權杖；
快照裡的數字、AI 名稱與其他內容，中繼都看不到。

## 快照

```json
{
  "format": "sentripet-phone",
  "version": 1,
  "appVersion": "3.0.0",
  "language": "zh-TW",
  "updatedAt": "2026-12-02T08:00:00Z",
  "lan": ["192.168.1.20:47292"],
  "providers": [
    {
      "id": "claude", "name": "Claude", "color": "#D97757", "plan": "Max 5x",
      "hasData": true, "active": true, "stale": false, "unlimited": false,
      "remaining": 58.3, "mood": "good", "observedAt": "2026-12-02T07:57:00Z",
      "meters": [
        {
          "key": "five_hour", "label": "5 小時", "shortLabel": "5h", "windowMinutes": 300,
          "unlimited": false, "remaining": 58.3, "estimated": true,
          "resetsAt": "2026-12-02T10:13:00Z", "resetEstimated": false, "runsOutAt": null, "value": null
        }
      ],
      "resetCredits": { "available": 2, "nextExpiry": "2026-12-12T08:00:00Z" }
    }
  ],
  "events": [
    { "provider": "claude", "kind": "done", "at": "2026-12-02T07:59:00Z", "seconds": 61 }
  ]
}
```

各 AI 與各額度的欄位意義和 [usage.json](usage-json.zh-TW.md#欄位) 相同，但不含 `status`、`error`、`used` 與重置券的名稱。另外的欄位如下：

| 欄位 | 意義 |
|---|---|
| `format`、`version` | `"sentripet-phone"` 與 `1`；只有欄位改變意義或移除時才會提高版本號 |
| `language` | `label`、`shortLabel` 使用的語言 |
| `updatedAt` | 產生快照的時間（UTC）。數字改變時立即更新，數字沒變也每分鐘更新一次，所以 `updatedAt` 太舊就表示電腦關機或休眠 |
| `lan` | 這台電腦目前供「同一個 Wi-Fi 時直接傳」使用的位址 |
| `remote` | 只出現在同一個 Wi-Fi 下取得的快照，而且「在外面也能看」須為開啟：`pass`（[遠端通行證](#遠端通行證與-14-天的更新)，base64url）、`relay`（中繼的 https 位址）與 `days`（自這次取得起通行證的有效天數，14）。中繼上的快照不含 `remote` 與 `lan` |
| `events` | 最近的做完與等待紀錄，最新的在前：`provider`、`kind`（`done`、`waiting`、`permission`）、`at`（UTC）、`seconds`（那一輪花了幾秒，不明時為 null） |

重置時間是絕對時間，手機可以自己倒數；電腦關機時，手機也能判斷某個額度已經重置。

## 共用測試資料

[`mobile/shared/test-vectors.json`](../mobile/shared/test-vectors.json) 收錄一把固定的配對金鑰與推導出的值、數筆加密訊息與所用的 nonce、
必須拒絕的訊息、一個配對連結、一份完整的範例快照，以及一張遠端通行證與推導出的值、權杖雜湊值和一則加密後的通知。桌面版的核心測試會檢查這份資料，`node mobile/shared/check-vectors.mjs`
再以 WebCrypto 獨立驗算一次，手機 App 的測試也讀同一份檔案。這個程式也可以代替手機向電腦取資料：

```
node mobile/shared/check-vectors.mjs --fetch "sentripet://pair?v=1&s=…&l=192.168.1.20:47292"
```
