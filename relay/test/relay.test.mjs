// The relay's checks (node --test relay/test): requests and answers as in docs/phone-sync.md, with the remote pass of
// mobile/shared/test-vectors.json, time under the test's control and the push services stood in for.

import { test } from "node:test";
import assert from "node:assert/strict";
import { readFileSync } from "node:fs";
import worker from "../src/index.mjs";
import { LIMITS } from "../src/channel.mjs";
import { MemoryNamespace } from "../dev/memory.mjs";
import { apnsPayload, apnsToken, fcmAccess, fcmMessage, pushReady, sendPush } from "../src/push.mjs";
import { b64url, pemBytes, sha256hex } from "../src/util.mjs";

const vectors = JSON.parse(readFileSync(new URL("../../mobile/shared/test-vectors.json", import.meta.url), "utf8"));
const R = vectors.remote;
const sealedNote = Uint8Array.from(Buffer.from(R.notification.envelope.replace(/-/g, "+").replace(/_/g, "/"), "base64"));
const sealedSnapshot = Uint8Array.from(Buffer.from(vectors.sealed.at(-1).envelope.replace(/-/g, "+").replace(/_/g, "/"), "base64"));
const DAY = 24 * 60 * 60 * 1000;
const T0 = Date.UTC(2026, 11, 2, 8, 0, 0);

/** A relay with a clock and collected pushes. */
function relay({ push = true } = {}) {
  const clock = { now: T0 };
  const pushes = [];
  const env = push ? { APNS_KEY: "k", APNS_KEY_ID: "id", APNS_TEAM_ID: "team", APNS_TOPIC: "topic", FCM_SERVICE_ACCOUNT: "{}" } : {};
  env.CHANNELS = new MemoryNamespace(env, {
    now: () => clock.now,
    push: async (_env, device, sp, kind) => { pushes.push({ device, sp, kind }); return device.token.startsWith("gone") ? "gone" : "ok"; },
  });
  const call = (method, path, { token, headers = {}, body } = {}) => {
    const h = { ...headers };
    if (token) h.Authorization = `Bearer ${token}`;
    return worker.fetch(new Request(`https://relay.test${path}`, { method, headers: h, body }), env);
  };
  const base = `/v1/c/${R.relayChannel}`;
  const upload = (opts = {}) => call("PUT", `${base}/snapshot`, {
    token: opts.token ?? R.writeToken,
    headers: { "X-SentriPet-Read": R.readHash, "X-SentriPet-Expires": String(Math.floor((opts.expires ?? clock.now + 14 * DAY) / 1000)) },
    body: opts.body ?? sealedSnapshot,
  });
  const download = (token = R.readToken) => call("GET", `${base}/snapshot`, { token });
  const notify = (kind = "done", token = R.writeToken) => call("POST", `${base}/notify`, { token, headers: { "X-SentriPet-Kind": kind }, body: sealedNote });
  const device = (id, d, token = R.readToken) => call("PUT", `${base}/devices/${id}`, { token, body: JSON.stringify(d) });
  return { clock, pushes, env, call, base, upload, download, notify, device };
}

const ID = (n) => String(n).padStart(32, "0");

test("the shared vectors: the relay keeps only the hash of the read token", async () => {
  assert.equal(await sha256hex(R.readToken), R.readHash);
});

test("the computer uploads, the phone downloads exactly those bytes", async () => {
  const r = relay();
  assert.equal((await r.download()).status, 404, "nothing yet");
  assert.equal((await r.upload()).status, 204);
  const res = await r.download();
  assert.equal(res.status, 200);
  assert.deepEqual(new Uint8Array(await res.arrayBuffer()), sealedSnapshot);
  assert.equal(res.headers.get("X-SentriPet-Stored"), String(T0 / 1000));
  assert.equal(res.headers.get("Cache-Control"), "no-store");
});

test("tokens: the phone's cannot write, the computer's cannot read, others get nothing", async () => {
  const r = relay();
  await r.upload();
  r.clock.now += 30_000;
  assert.equal((await r.upload({ token: R.readToken })).status, 401, "the read token cannot upload");
  assert.equal((await r.download(R.writeToken)).status, 401, "the write token cannot read");
  assert.equal((await r.download("x".repeat(43))).status, 401);
  assert.equal((await r.call("GET", `${r.base}/snapshot`)).status, 401, "no token");
  assert.equal((await r.notify("done", R.readToken)).status, 401);
  assert.equal((await r.call("DELETE", r.base, { token: R.readToken })).status, 401);
});

test("the first upload needs the read token's hash; later ones may leave it out", async () => {
  const r = relay();
  const res = await r.call("PUT", `${r.base}/snapshot`, { token: R.writeToken, headers: { "X-SentriPet-Expires": String(T0 / 1000 + 3600) }, body: sealedSnapshot });
  assert.equal(res.status, 400);
  assert.equal((await r.upload()).status, 204);
});

test("limits: size, sealed messages only, at most one upload every 20 s, expiry within 14 days", async () => {
  const r = relay();
  assert.equal((await r.upload({ body: new Uint8Array(LIMITS.snapshotBytes + 1).fill(1) })).status, 413);
  assert.equal((await r.upload({ body: new TextEncoder().encode("{\"plain\":\"json is refused\"}") })).status, 400);
  assert.equal((await r.upload({ expires: T0 + 15 * DAY })).status, 400, "more than 14 days ahead");
  assert.equal((await r.upload({ expires: T0 - 1000 })).status, 400, "already past");
  assert.equal((await r.upload()).status, 204);
  r.clock.now += 5_000;
  const soon = await r.upload();
  assert.equal(soon.status, 429);
  assert.equal(soon.headers.get("Retry-After"), "15");
  r.clock.now += 15_000;
  assert.equal((await r.upload()).status, 204);
});

test("14 days: after the pass expires the phone gets 410 and everything is gone", async () => {
  const r = relay();
  await r.upload({ expires: T0 + 14 * DAY });
  r.clock.now = T0 + 14 * DAY - 1000;
  assert.equal((await r.download()).status, 200);
  r.clock.now = T0 + 14 * DAY;
  assert.equal((await r.download()).status, 410);
  assert.equal((await r.download()).status, 404, "deleted: nothing left to say");
  // back on the same Wi-Fi: the computer uploads again and it works again
  assert.equal((await r.upload()).status, 204);
  assert.equal((await r.download()).status, 200);
});

test("the alarm deletes the channel when the pass expires, even with nobody asking", async () => {
  const r = relay();
  await r.upload();
  const channel = r.env.CHANNELS.get(R.relayChannel);
  assert.equal(await channel.storage.getAlarm(), T0 + 14 * DAY);
  await channel.alarm();
  assert.equal(await channel.storage.get("snapshot"), undefined);
  assert.equal(await channel.storage.get("auth"), undefined);
});

test("the computer deletes the channel (unpair, away from home off)", async () => {
  const r = relay();
  await r.upload();
  assert.equal((await r.call("DELETE", r.base, { token: R.writeToken })).status, 204);
  assert.equal((await r.download()).status, 404);
  assert.equal((await r.call("DELETE", r.base, { token: R.writeToken })).status, 204, "deleting twice is fine");
});

test("notifications go to the phones that want that kind, as the sealed bytes", async () => {
  const r = relay();
  await r.upload();
  assert.equal((await r.device(ID(1), { platform: "apns", token: "a1b2c3d4e5f6a7b8", kinds: ["done"] })).status, 204);
  assert.equal((await r.device(ID(2), { platform: "fcm", token: "fcm-token-123456", kinds: ["done", "waiting"] })).status, 204);
  const res = await r.notify("waiting");
  assert.equal(res.status, 202);
  assert.equal(res.headers.get("X-SentriPet-Devices"), "1");
  assert.deepEqual(r.pushes.map((p) => [p.device.platform, p.kind, p.sp]), [["fcm", "waiting", b64url(sealedNote)]]);
  r.clock.now += 3_000;
  await r.notify("done");
  assert.equal(r.pushes.length, 3);
  assert.equal(r.pushes[1].sp, R.notification.envelope, "the same bytes the computer sealed");
});

test("notification limits: kind, size, one every 2 s, 300 a day; a phone whose token is gone is forgotten", async () => {
  const r = relay();
  await r.upload();
  assert.equal((await r.call("POST", `${r.base}/notify`, { token: R.writeToken, headers: { "X-SentriPet-Kind": "secret-kind" }, body: sealedNote })).status, 400);
  assert.equal((await r.call("POST", `${r.base}/notify`, { token: R.writeToken, headers: { "X-SentriPet-Kind": "done" }, body: new Uint8Array(5000).fill(1) })).status, 413);
  await r.device(ID(1), { platform: "apns", token: "gone-0123456789", kinds: ["done"] });
  assert.equal((await r.notify()).status, 202);
  assert.equal((await r.notify()).status, 429, "too soon");
  r.clock.now += 2_000;
  await r.notify();
  assert.equal(r.pushes.length, 1, "the gone phone got one and was forgotten");
  const channel = r.env.CHANNELS.get(R.relayChannel);
  await channel.storage.put("notified", { day: new Date(r.clock.now).toISOString().slice(0, 10), n: 300, last: 0 });
  r.clock.now += 5_000;
  assert.equal((await r.notify()).status, 429, "300 a day");
});

test("devices: only with the read token, at most five, 501 when the relay cannot send to that platform", async () => {
  const r = relay();
  assert.equal((await r.device(ID(1), { platform: "apns", token: "abcdef0123456789" })).status, 404, "no channel yet");
  await r.upload();
  assert.equal((await r.device(ID(1), { platform: "apns", token: "abcdef0123456789" }, R.writeToken)).status, 401);
  assert.equal((await r.device(ID(1), { platform: "email", token: "abcdef0123456789" })).status, 400);
  assert.equal((await r.device(ID(1), { platform: "apns", token: "bad token!" })).status, 400);
  for (let i = 1; i <= 7; i++) {
    r.clock.now += 1000;
    assert.equal((await r.device(ID(i), { platform: "apns", token: `token-${i}-abcdefgh` })).status, 204);
  }
  const devices = await r.env.CHANNELS.get(R.relayChannel).storage.get("devices");
  assert.deepEqual(Object.keys(devices).sort(), [3, 4, 5, 6, 7].map(ID), "the five newest stay");
  assert.deepEqual(devices[ID(7)].kinds, ["done", "waiting", "permission"], "all kinds by default");
  assert.equal((await r.call("DELETE", `${r.base}/devices/${ID(7)}`, { token: R.readToken })).status, 204);
  const without = relay({ push: false });
  await without.upload();
  assert.equal((await without.device(ID(1), { platform: "apns", token: "abcdef0123456789" })).status, 501);
});

test("routing: unknown paths and methods", async () => {
  const r = relay();
  assert.equal((await r.call("GET", "/")).status, 200);
  assert.equal((await r.call("GET", "/v1/c/NOT-A-CHANNEL/snapshot")).status, 404);
  assert.equal((await r.call("POST", `${r.base}/snapshot`, { token: R.writeToken })).status, 405);
  assert.equal((await r.call("GET", `${r.base}/other`)).status, 404);
});

// ------------------------------------------------------------------------------------------------- the push services

async function pem(key) {
  const der = new Uint8Array(await crypto.subtle.exportKey("pkcs8", key));
  return `-----BEGIN PRIVATE KEY-----\n${Buffer.from(der).toString("base64").match(/.{1,64}/g).join("\n")}\n-----END PRIVATE KEY-----\n`;
}

const fromB64url = (s) => Uint8Array.from(Buffer.from(s.replace(/-/g, "+").replace(/_/g, "/"), "base64"));

test("APNs: a provider token Apple can verify, and the request it gets", async () => {
  const pair = await crypto.subtle.generateKey({ name: "ECDSA", namedCurve: "P-256" }, true, ["sign", "verify"]);
  const env = { APNS_KEY: await pem(pair.privateKey), APNS_KEY_ID: "KEY123", APNS_TEAM_ID: "TEAM456", APNS_TOPIC: "io.github.daven55663.sentripet" };
  assert.ok(pushReady(env, "apns") && pushReady(env, "apns-dev") && !pushReady(env, "fcm"));
  const jwt = await apnsToken(env, T0);
  const [head, claims, sig] = jwt.split(".");
  assert.deepEqual(JSON.parse(Buffer.from(fromB64url(head)).toString()), { alg: "ES256", kid: "KEY123" });
  assert.deepEqual(JSON.parse(Buffer.from(fromB64url(claims)).toString()), { iss: "TEAM456", iat: T0 / 1000 });
  assert.ok(await crypto.subtle.verify({ name: "ECDSA", hash: "SHA-256" }, pair.publicKey, fromB64url(sig), new TextEncoder().encode(`${head}.${claims}`)), "the signature verifies");

  const seen = [];
  const fake = (status, body = "") => async (url, init) => { seen.push({ url, init }); return new Response(body, { status }); };
  assert.equal(await sendPush(env, { platform: "apns", token: "abc123" }, "SEALED", "done", fake(200)), "ok");
  assert.equal(seen[0].url, "https://api.push.apple.com/3/device/abc123");
  assert.equal(seen[0].init.headers["apns-topic"], "io.github.daven55663.sentripet");
  assert.equal(seen[0].init.headers["apns-push-type"], "alert");
  assert.deepEqual(JSON.parse(seen[0].init.body), apnsPayload("SEALED", "done"));
  assert.equal(JSON.parse(seen[0].init.body).aps["mutable-content"], 1, "the notification service extension opens it");
  assert.equal(await sendPush(env, { platform: "apns-dev", token: "abc123" }, "S", "done", fake(200)), "ok");
  assert.equal(seen[1].url, "https://api.sandbox.push.apple.com/3/device/abc123", "development builds: the sandbox");
  assert.equal(await sendPush(env, { platform: "apns", token: "x" }, "S", "done", fake(410)), "gone");
  assert.equal(await sendPush(env, { platform: "apns", token: "x" }, "S", "done", fake(400, JSON.stringify({ reason: "BadDeviceToken" }))), "gone");
  assert.equal(await sendPush(env, { platform: "apns", token: "x" }, "S", "done", fake(500)), "failed");
});

test("FCM: the service account's OAuth token, then a data message", async () => {
  const pair = await crypto.subtle.generateKey({ name: "RSASSA-PKCS1-v1_5", modulusLength: 2048, publicExponent: new Uint8Array([1, 0, 1]), hash: "SHA-256" }, true, ["sign", "verify"]);
  const account = { project_id: "sentripet-test", client_email: "relay@sentripet-test.iam.gserviceaccount.com", private_key: await pem(pair.privateKey), token_uri: "https://oauth2.googleapis.com/token" };
  const env = { FCM_SERVICE_ACCOUNT: JSON.stringify(account) };
  assert.ok(pushReady(env, "fcm") && !pushReady(env, "apns"));
  const seen = [];
  const fake = async (url, init) => {
    seen.push({ url, init });
    if (url === account.token_uri) {
      const assertion = new URLSearchParams(init.body).get("assertion");
      const [head, claims, sig] = assertion.split(".");
      const ok = await crypto.subtle.verify("RSASSA-PKCS1-v1_5", pair.publicKey, fromB64url(sig), new TextEncoder().encode(`${head}.${claims}`));
      const c = JSON.parse(Buffer.from(fromB64url(claims)).toString());
      return ok && c.scope === "https://www.googleapis.com/auth/firebase.messaging" && c.iss === account.client_email
        ? Response.json({ access_token: "ya29.test", expires_in: 3600 }) : new Response("bad", { status: 400 });
    }
    return url.includes("/fcm-gone-") || init.body.includes("fcm-gone") ? new Response("", { status: 404 }) : Response.json({ name: "projects/x/messages/1" });
  };
  assert.equal(await fcmAccess(account, fake, T0), "ya29.test");
  assert.equal(await sendPush(env, { platform: "fcm", token: "fcm-device-token" }, "SEALED", "waiting", fake), "ok");
  const send = seen.find((s) => s.url.endsWith("/messages:send"));
  assert.equal(send.url, "https://fcm.googleapis.com/v1/projects/sentripet-test/messages:send");
  assert.equal(send.init.headers.authorization, "Bearer ya29.test");
  assert.deepEqual(JSON.parse(send.init.body), fcmMessage("fcm-device-token", "SEALED", "waiting"));
  assert.equal(await sendPush(env, { platform: "fcm", token: "fcm-gone-token" }, "S", "done", fake), "gone");
});

test("PEM keys: with real or escaped line breaks (as in a JSON value)", () => {
  const body = "MIGHAgEAMBMGByqGSM49AgEGCCqGSM49AwEHBG0wawIBAQQg";
  assert.deepEqual(pemBytes(`-----BEGIN PRIVATE KEY-----\n${body}\n-----END PRIVATE KEY-----`), pemBytes(`-----BEGIN PRIVATE KEY-----\\n${body}\\n-----END PRIVATE KEY-----`));
});
