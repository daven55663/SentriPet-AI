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
- **Where it goes**: *directly on the same Wi-Fi* — the phone asks the computer, no server in between — and, only when
  you also turn on *away from home*, through the [encrypted relay](#away-from-home-the-encrypted-relay), which only ever
  sees ciphertext. SentriPet's relay is the default; you can run your own.
- **Away from home needs the same Wi-Fi every 14 days.** The phone gets its key for the relay only on the computer's
  Wi-Fi, and it lasts 14 days from the last time it was there.
- **Unpairing**: *Unpair all phones → New key* replaces the key and deletes everything on the relay; phones paired before
  get nothing more.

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

Later versions may add parameters; apps ignore the ones they don't know. (The relay's address comes in the snapshot.)

## Keys

Three values come from the secret by HKDF-SHA256 (RFC 5869) with an empty salt; none of them reveals the secret or the other two.

| Value | `info` (ASCII) | Length | Written as |
|---|---|---|---|
| Encryption key | `SentriPet phone v1 key` | 32 bytes | — (AES-256-GCM key) |
| Channel | `SentriPet phone v1 channel` | 16 bytes | lowercase hex — reserved; the relay uses the [remote pass](#the-remote-pass-and-the-14-day-renewal)'s channel |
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

## Away from home: the encrypted relay

When *away from home* is on (Settings → Phone), the computer also leaves the sealed snapshot with a relay on the
internet, so the phone updates over mobile data too, and it sends notifications through the relay when Claude Code or
Codex finishes or waits for you. The relay is a small open-source program ([`relay/`](../relay), a Cloudflare Worker).
SentriPet's own relay is the default; anyone can run their own and enter its address on the computer.

### The remote pass and the 14-day renewal

The relay never gets the pairing secret. The computer makes a separate **remote pass** (32 random bytes) and hands it
to the phone only inside the snapshot it serves on the same Wi-Fi (the field `remote`); the relay's copy never contains
it. Being on the computer's Wi-Fi is what shows that the phone is yours:

- Every time a phone gets the snapshot on the same Wi-Fi, the pass is renewed for **14 days**, on the computer, on the
  relay and on the phone. At home this happens by itself (the app or its background refresh); there is nothing to do.
- A phone that has not been on the computer's Wi-Fi for 14 days gets no numbers and no notifications away from home
  until it is back once. It reminds you two days before.
- The relay deletes everything about the pass when it expires, even when the computer is off by then. *Unpair all
  phones* and turning *away from home* off delete it at once.

Four values come from the pass by HKDF-SHA256 with an empty salt, as above:

| Value | `info` (ASCII) | Length | Written as |
|---|---|---|---|
| Relay key | `SentriPet relay v1 key` | 32 bytes | — (AES-256-GCM key of the relay's snapshot and the notifications) |
| Relay channel | `SentriPet relay v1 channel` | 16 bytes | lowercase hex — the relay's name for this pass |
| Read token | `SentriPet relay v1 read` | 32 bytes | base64url without padding — the phone's |
| Write token | `SentriPet relay v1 write` | 32 bytes | base64url without padding — the computer's |

The relay keeps only the SHA-256 of the two tokens (from the first upload) and sealed messages, sealed as in
[Encrypted message](#encrypted-message) with the relay key.

### Relay requests

Every path starts with `/v1/c/<relay channel>`; the token goes in `Authorization: Bearer <token>`.

| Request | From | Body | Answers |
|---|---|---|---|
| `PUT /snapshot` | computer | The sealed snapshot (at most 64 KiB), with `X-SentriPet-Read: <SHA-256 of the read token's ASCII text, hex>` and `X-SentriPet-Expires: <Unix seconds>` (at most 14 days ahead) | `204`; `401` wrong token; `413` too big; `429` too soon (one every 20 s; `Retry-After`) |
| `GET /snapshot` | phone | — | `200` the sealed snapshot; `404` none yet; `401`; `410` the pass expired (back to the same Wi-Fi once) |
| `POST /notify` | computer | A sealed notification (at most 4 KiB), with `X-SentriPet-Kind: done`, `waiting` or `permission` | `202` with `X-SentriPet-Devices: <how many got it>`; `429` |
| `PUT /devices/<id>` | phone | `{"platform": "apns", "token": "<push token>", "kinds": ["done", "waiting", "permission"]}`; the platform is `apns`, `apns-dev` (development builds) or `fcm` | `204`; `501` this relay cannot send to that platform |
| `DELETE /devices/<id>` | phone | — | `204` |
| `DELETE` (the channel) | computer | — | `204`: everything about the pass is gone |

`<id>` is a random id the phone picks once (16 bytes, hex); a pass keeps at most 5 phones. The computer uploads when a
number changes (at most once a minute) and at least every 10 minutes, and only while the pass is valid.

### Notifications

A notification's plaintext is a small JSON object:

```json
{ "provider": "claude", "name": "Claude", "kind": "done", "at": "2026-12-02T07:59:00Z", "seconds": 61 }
```

The relay passes the sealed bytes on to Apple's push service (APNs) or Firebase Cloud Messaging (FCM) as they are (the
field `sp`, base64url); the phone opens them and writes the text itself, in its own language. On an iPhone a
notification service extension does this before the notification shows; when it cannot (the pass expired), a plain
"SentriPet" notification appears instead.

What the relay sees: the channel, when uploads and notifications happen and how big they are, the kind of each
notification (so each phone gets only the kinds it chose) and the phones' push tokens. Not the numbers, the AI names or
anything else in the snapshot.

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
| `remote` | Only in the snapshot served on the same Wi-Fi, while *away from home* is on: `pass` (the [remote pass](#the-remote-pass-and-the-14-day-renewal), base64url), `relay` (the relay's https address) and `days` (how long the pass lasts from this fetch, 14). The relay's copy leaves out `remote` and `lan` |
| `events` | The last done / waiting moments, newest first: `provider`, `kind` (`done`, `waiting`, `permission`), `at` (UTC), `seconds` (how long the turn took, or null) |

Reset times are absolute, so the phone counts them down by itself and can tell when a window has reset even while the
computer is off.

## Test vectors

[`mobile/shared/test-vectors.json`](../mobile/shared/test-vectors.json) holds a fixed secret with its derived values,
sealed messages with their nonces, messages that must be rejected, a pairing link, a full example snapshot, and a remote
pass with its derived values, token hash and a sealed notification. The
desktop's core tests check it, `node mobile/shared/check-vectors.mjs` checks it again with WebCrypto, and the phone apps'
tests read the same file. The script also stands in for a phone:

```
node mobile/shared/check-vectors.mjs --fetch "sentripet://pair?v=1&s=…&l=192.168.1.20:47292"
```
