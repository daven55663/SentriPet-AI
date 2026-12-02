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
- **傳送的路徑**：目前只有「同一個 Wi-Fi 時直接傳」，由手機直接向電腦拿資料，中間不經過任何伺服器。讓手機在外面也能更新、
  也負責推播的加密中繼排在階段四（[#51](https://github.com/daven55663/SentriPet-AI/issues/51)），中繼只會拿到密文，也可以自行架設。
- **解除配對**：在「解除所有手機的配對」按下「換新金鑰」會換掉金鑰，之前配對的手機就收不到任何資料。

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

之後的版本可能增加參數（例如中繼的位址），App 遇到不認得的參數時略過即可。

## 金鑰

配對金鑰以 HKDF-SHA256（RFC 5869，salt 為空）推導出下表的三個值，由其中任何一個值都推不回配對金鑰，也推不出另外兩個值。

| 值 | `info`（ASCII） | 長度 | 表示方式 |
|---|---|---|---|
| 加密金鑰 | `SentriPet phone v1 key` | 32 位元組 | 不對外顯示（AES-256-GCM 的金鑰） |
| 頻道 | `SentriPet phone v1 channel` | 16 位元組 | 小寫十六進位，是中繼辨識這組配對的名稱 |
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
| `events` | 最近的做完與等待紀錄，最新的在前：`provider`、`kind`（`done`、`waiting`、`permission`）、`at`（UTC）、`seconds`（那一輪花了幾秒，不明時為 null） |

重置時間是絕對時間，手機可以自己倒數；電腦關機時，手機也能判斷某個額度已經重置。

## 共用測試資料

[`mobile/shared/test-vectors.json`](../mobile/shared/test-vectors.json) 收錄一把固定的配對金鑰與推導出的值、數筆加密訊息與所用的 nonce、
必須拒絕的訊息、一個配對連結，以及一份完整的範例快照。桌面版的核心測試會檢查這份資料，`node mobile/shared/check-vectors.mjs`
再以 WebCrypto 獨立驗算一次，手機 App 的測試也讀同一份檔案。這個程式也可以代替手機向電腦取資料：

```
node mobile/shared/check-vectors.mjs --fetch "sentripet://pair?v=1&s=…&l=192.168.1.20:47292"
```
