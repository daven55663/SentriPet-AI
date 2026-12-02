# Phone sync: how it works

**English** | [繁體中文](phone-sync.zh-TW.md)

SentriPet 3.0 brings your quota to iPhone and Android widgets ([roadmap](https://github.com/daven55663/SentriPet-AI/issues/47)).
The phone cannot see your usage — it lives on your computer — so the desktop app sends it an encrypted **usage snapshot**.
This page describes what is sent and how, for anyone who wants to check it and for the phone apps, which follow it.
The phone apps are still in development; the desktop side is ready (Settings → Phone).

## Privacy

- **Off by default.** Nothing is sent until you turn on *Settings → Phone → Phone sync*.
- **What is sent**: each AI's id, name, colour and plan; the remaining % and reset time of each window, and whether a
  number is an estimate; how many reset credits there are and when the first expires; when Claude Code or Codex finished
  or started waiting for you (the last 10, at most an hour old); this computer's addresses on the local network.
- **What is never sent**: e-mail addresses, folder paths or project names, chat contents or titles, error messages,
  sign-in credentials (SentriPet never reads them in the first place).
- **Only your phone can read it.** Everything is encrypted with a key that only this computer and the phones that scanned
  its QR code have. The key is in `phone.json` in the settings folder, not in `settings.json`.
- **Where it goes**: today only *directly on the same Wi-Fi* — the phone asks the computer, no server in between.
  The encrypted relay (so the phone also updates away from home, and for notifications) comes in phase 4
  ([#51](https://github.com/daven55663/SentriPet-AI/issues/51)); it will only ever see ciphertext, and you will be able
  to run your own.
- **Unpairing**: *Unpair all phones → New key* replaces the key; phones paired before get nothing more.

## Pairing link (the QR code)

```
sentripet://pair?v=1&s=<secret>&n=<computer name>&l=<host:port>,<host:port>
```

| Parameter | Meaning |
|---|---|
| `v` | Link version, `1` |
| `s` | The pairing secret: 32 random bytes, base64url without padding |
| `n` | This computer's name, percent-encoded (so the phone can tell computers apart); may be missing |
| `l` | Where the phone finds the computer on the local network, comma-separated `IPv4:port`; missing while *directly on the same Wi-Fi* is off |

Later versions may add parameters (the relay address); apps ignore the ones they don't know.

## Keys

Three values come from the secret by HKDF-SHA256 (RFC 5869) with an empty salt; none of them reveals the secret or the other two.

| Value | `info` (ASCII) | Length | Written as |
|---|---|---|---|
| Encryption key | `SentriPet phone v1 key` | 32 bytes | — (AES-256-GCM key) |
| Channel | `SentriPet phone v1 channel` | 16 bytes | lowercase hex — the relay's name for this pairing |
| Token | `SentriPet phone v1 token` | 32 bytes | base64url without padding — what the phone shows to get the snapshot |

## Encrypted message

```
0x01 ‖ nonce (12 bytes) ‖ ciphertext ‖ tag (16 bytes)
```

AES-256-GCM with a random 96-bit nonce and the first byte (`0x01`, the format version) as associated data. After the
first byte it is exactly CryptoKit's `AES.GCM.SealedBox(combined:)`; on Android, `Cipher("AES/GCM/NoPadding")` with
`GCMParameterSpec(128, nonce)` and `updateAAD(byteArrayOf(1))` opens it. A message that does not open (another key,
changed on the way, another version) is dropped. The plaintext is the snapshot as UTF-8 JSON.

## On the same Wi-Fi

```
GET /sentripet/v1/snapshot HTTP/1.1
Authorization: Bearer <token>
```

on port 47292 (`phonePort` in `settings.json`) answers `200` with the encrypted message
(`application/octet-stream`), `401` for a missing or wrong token (pair again), `503` right after start-up. The server
runs only while phone sync and *directly on the same Wi-Fi* are on. The phone tries the addresses from the pairing link,
and the snapshot carries the current ones (`lan`), so it follows when they change.

## The snapshot

```json
{
  "format": "sentripet-phone",
  "version": 1,
  "appVersion": "3.0.0",
  "language": "en",
  "updatedAt": "2026-12-02T08:00:00Z",
  "lan": ["192.168.1.20:47292"],
  "providers": [
    {
      "id": "claude", "name": "Claude", "color": "#D97757", "plan": "Max 5x",
      "hasData": true, "active": true, "stale": false, "unlimited": false,
      "remaining": 58.3, "mood": "good", "observedAt": "2026-12-02T07:57:00Z",
      "meters": [
        {
          "key": "five_hour", "label": "5 hours", "shortLabel": "5h", "windowMinutes": 300,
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

The provider and meter fields mean the same as in [usage.json](usage-json.md#fields), without `status`, `error`,
`used` and the reset credits' titles. In addition:

| Field | Meaning |
|---|---|
| `format`, `version` | `"sentripet-phone"` and `1`; the version goes up only when a field changes meaning or goes away |
| `language` | The language of `label` and `shortLabel` |
| `updatedAt` | When the snapshot was made (UTC). It is renewed when a number changes and at least once a minute, so an old `updatedAt` means the computer is off or asleep |
| `lan` | This computer's current addresses for *directly on the same Wi-Fi* |
| `events` | The last done / waiting moments, newest first: `provider`, `kind` (`done`, `waiting`, `permission`), `at` (UTC), `seconds` (how long the turn took, or null) |

Reset times are absolute, so the phone counts them down by itself and can tell when a window has reset even while the
computer is off.

## Test vectors

[`mobile/shared/test-vectors.json`](../mobile/shared/test-vectors.json) holds a fixed secret with its derived values,
sealed messages with their nonces, messages that must be rejected, a pairing link and a full example snapshot. The
desktop's core tests check it, `node mobile/shared/check-vectors.mjs` checks it again with WebCrypto, and the phone apps'
tests read the same file. The script also stands in for a phone:

```
node mobile/shared/check-vectors.mjs --fetch "sentripet://pair?v=1&s=…&l=192.168.1.20:47292"
```
