# SentriPet relay

The encrypted relay behind *away from home* (3.0 phase 4, [#51](https://github.com/daven55663/SentriPet-AI/issues/51)):
the desktop app leaves the sealed usage snapshot here, the phone apps read it over mobile data, and done / waiting
moments go out as push notifications. It only ever holds ciphertext — the key stays on the computer and the phones —
and everything about a pass is deleted when it expires (14 days after the phone was last on the computer's Wi-Fi).
Requests, keys and what the relay can see: [docs/phone-sync.md](../docs/phone-sync.md#away-from-home-the-encrypted-relay).

It is a Cloudflare Worker with one Durable Object per channel, plain JavaScript without dependencies. SentriPet's own
relay is the default in the apps; anyone can run their own and enter its address on the computer (`phoneRelay` in
`settings.json`).

| File | |
|---|---|
| `src/index.mjs` | the Worker: routes `/v1/c/<channel>/…` to the channel's Durable Object |
| `src/channel.mjs` | a channel: tokens, the snapshot, expiry, the phones' push targets, limits |
| `src/push.mjs` | Apple Push Notification service (ES256 provider token) and Firebase Cloud Messaging (HTTP v1, service account) |
| `dev.mjs`, `dev/memory.mjs` | the relay on this computer, with the storage in memory and notifications collected instead of sent |
| `test/relay.test.mjs` | its checks, against the shared test vectors in `mobile/shared/test-vectors.json` |

## Try it

Needs only Node 20 or newer.

```sh
node --test relay/test/relay.test.mjs   # the checks
node relay/dev.mjs                      # a relay on http://127.0.0.1:8787 (GET /dev/pushes lists the notifications)
bash mobile/shared/e2e-relay.sh         # end to end: the desktop's phone sync with sample numbers, this relay, a stand-in phone
```

The desktop app uses a local relay with `"phoneRelay": "http://127.0.0.1:8787"` in `settings.json` (plain http is
accepted only on this computer). `npx wrangler@4 dev` runs the same code in Cloudflare's own runtime (workerd) without
an account.

## Deploy

1. A Cloudflare account (the free plan is enough to start), then in this folder `npx wrangler@4 login`.
2. `npx wrangler@4 deploy`. Wrangler prints the address, `https://sentripet-relay.<your subdomain>.workers.dev`.
3. Notifications (optional; without them the relay still serves *away from home*):
   - iPhone: in the Apple Developer account, *Certificates, Identifiers & Profiles → Keys*, a key with *Apple Push
     Notifications service*. Then `npx wrangler@4 secret put APNS_KEY < AuthKey_XXXXXXXXXX.p8`, and `APNS_KEY_ID` (the
     key's id) and `APNS_TEAM_ID` the same way. `APNS_TOPIC` in `wrangler.toml` is the app's bundle id.
   - Android: in the Firebase project, *Project settings → Service accounts → Generate new private key*, then
     `npx wrangler@4 secret put FCM_SERVICE_ACCOUNT < the-key.json`. The app is built with the same project's values
     (mobile/android/README.md).
4. On the computer: `"phoneRelay": "https://sentripet-relay.<your subdomain>.workers.dev"` in `settings.json`, or, for
   SentriPet's own relay, `RelayClient.Official` in `src/Core/PhoneRelay.cs`.

Cost: the Workers Free plan has 100,000 Worker requests and 100,000 Durable Object requests a day. One person's
computer and phone make a few hundred a day (an upload when a number changes, at most once a minute, and every ten
minutes otherwise; the phone's reads; the notifications), so the free plan carries roughly two hundred people; the paid
plan starts at 5 US dollars a month. When the day's requests run out, *away from home* waits until the next day;
*directly on the same Wi-Fi* is not affected.

## Limits

| | |
|---|---|
| Snapshot | at most 64 KiB, one upload every 20 s per channel |
| Notification | at most 4 KiB, one every 2 s and 300 a day per channel |
| Phones | at most 5 per channel; a phone whose push token is no longer valid is forgotten |
| Expiry | at most 14 days ahead, set by the computer on every upload; the channel deletes itself then |
