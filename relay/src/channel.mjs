// One relay channel = one remote pass (docs/phone-sync.md, "Away from home: the encrypted relay"). A Cloudflare
// Durable Object: every request for a channel goes to the same instance, so its storage needs no locking.
//
// It keeps only: the SHA-256 of the computer's and the phone's token (from the first upload), the newest sealed
// snapshot, when the pass expires, the phones' push targets and two counters. It never sees a key.

import { sendPush, pushReady } from "./push.mjs";
import { b64url, sha256hex, sameText } from "./util.mjs";

const DAY = 24 * 60 * 60 * 1000;
export const LIMITS = {
  snapshotBytes: 64 * 1024,
  notificationBytes: 4 * 1024,
  deviceBytes: 4 * 1024,
  snapshotEveryMs: 20 * 1000,
  notifyEveryMs: 2 * 1000,
  notificationsPerDay: 300,
  devices: 5,
  passDays: 14,
};
const KINDS = ["done", "waiting", "permission"];
const PLATFORMS = ["apns", "apns-dev", "fcm"];

export class Channel {
  /**
   * @param state  the Durable Object state (storage: get, put, delete, deleteAll, setAlarm, deleteAlarm)
   * @param env    the Worker's environment (push credentials)
   * @param deps   for the tests: now() and push(env, device, sp, kind)
   */
  constructor(state, env, deps = {}) {
    this.storage = state.storage;
    this.env = env ?? {};
    this.now = deps.now ?? (() => Date.now());
    this.push = deps.push ?? sendPush;
  }

  async fetch(request) {
    const url = new URL(request.url);
    const m = /^\/v1\/c\/[0-9a-f]{32}(\/.*)?$/.exec(url.pathname);
    if (!m) return answer(404, "not found");
    const rest = m[1] ?? "";
    const method = request.method;
    try {
      if (rest === "/snapshot" && method === "PUT") return await this.upload(request);
      if (rest === "/snapshot" && method === "GET") return await this.download(request);
      if (rest === "/notify" && method === "POST") return await this.notify(request);
      const device = /^\/devices\/([0-9a-f]{32})$/.exec(rest);
      if (device && method === "PUT") return await this.addDevice(request, device[1]);
      if (device && method === "DELETE") return await this.removeDevice(request, device[1]);
      if (rest === "" && method === "DELETE") return await this.remove(request);
      return answer(rest === "/snapshot" || rest === "/notify" || device || rest === "" ? 405 : 404, "not here");
    } catch (e) {
      return answer(500, "relay error");
    }
  }

  /** The pass ran out: everything goes (also when nobody asks again). */
  async alarm() {
    await this.storage.deleteAll();
  }

  // ------------------------------------------------------------------------------------------------ the computer

  async upload(request) {
    const auth = await this.storage.get("auth");
    const write = bearer(request);
    if (!write) return answer(401, "no token");
    const writeHash = await sha256hex(write);
    if (auth && !sameText(writeHash, auth.write)) return answer(401, "wrong token");
    const readHash = (request.headers.get("X-SentriPet-Read") ?? "").toLowerCase();
    if (!auth && !/^[0-9a-f]{64}$/.test(readHash)) return answer(400, "X-SentriPet-Read missing");
    const now = this.now();
    const expires = Number(request.headers.get("X-SentriPet-Expires")) * 1000;
    if (!Number.isFinite(expires) || expires <= now || expires > now + LIMITS.passDays * DAY + 60 * 60 * 1000) return answer(400, "X-SentriPet-Expires out of range");
    const last = (await this.storage.get("lastPut")) ?? 0;
    if (now - last < LIMITS.snapshotEveryMs) return tooSoon(last + LIMITS.snapshotEveryMs - now);
    const body = await readBody(request, LIMITS.snapshotBytes);
    if (body === null) return answer(413, "too big");
    if (!sealed(body)) return answer(400, "not a sealed message");
    if (!auth) await this.storage.put("auth", { write: writeHash, read: readHash });
    await this.storage.put("snapshot", body);
    await this.storage.put("stored", now);
    await this.storage.put("lastPut", now);
    await this.storage.put("expires", expires);
    await this.storage.setAlarm(expires);
    return answer(204);
  }

  async notify(request) {
    const auth = await this.storage.get("auth");
    if (!auth) return answer(404, "no such channel");
    const write = bearer(request);
    if (!write || !sameText(await sha256hex(write), auth.write)) return answer(401, "wrong token");
    if (await this.expired()) return answer(410, "the pass expired");
    const kind = request.headers.get("X-SentriPet-Kind") ?? "";
    if (!KINDS.includes(kind)) return answer(400, "unknown kind");
    const now = this.now();
    const day = new Date(now).toISOString().slice(0, 10);
    const count = (await this.storage.get("notified")) ?? { day, n: 0, last: 0 };
    if (count.day !== day) { count.day = day; count.n = 0; }
    if (now - count.last < LIMITS.notifyEveryMs) return tooSoon(count.last + LIMITS.notifyEveryMs - now);
    if (count.n >= LIMITS.notificationsPerDay) return tooSoon(DAY - (now % DAY));
    const body = await readBody(request, LIMITS.notificationBytes);
    if (body === null) return answer(413, "too big");
    if (!sealed(body)) return answer(400, "not a sealed message");
    count.n++;
    count.last = now;
    await this.storage.put("notified", count);

    const devices = (await this.storage.get("devices")) ?? {};
    const sp = b64url(body);
    const targets = Object.entries(devices).filter(([, d]) => d.kinds.includes(kind));
    const results = await Promise.all(targets.map(([, d]) => this.push(this.env, d, sp, kind).catch(() => "failed")));
    let sent = 0, gone = false;
    targets.forEach(([id], i) => {
      if (results[i] === "ok") sent++;
      if (results[i] === "gone") { delete devices[id]; gone = true; }
    });
    if (gone) await this.storage.put("devices", devices);
    return answer(202, "", { "X-SentriPet-Devices": String(sent) });
  }

  async remove(request) {
    const auth = await this.storage.get("auth");
    if (!auth) return answer(204);
    const write = bearer(request);
    if (!write || !sameText(await sha256hex(write), auth.write)) return answer(401, "wrong token");
    await this.storage.deleteAll();
    await this.storage.deleteAlarm();
    return answer(204);
  }

  // ------------------------------------------------------------------------------------------------ the phone

  /** The phone's checks: 404 nothing here (yet), 401 another token, 410 the pass ran out. Null when it may go on. */
  async phone(request) {
    const auth = await this.storage.get("auth");
    if (!auth) return answer(404, "nothing here yet");
    const read = bearer(request);
    if (!read || !sameText(await sha256hex(read), auth.read)) return answer(401, "wrong token");
    if (await this.expired()) return answer(410, "the pass expired: back on the computer's Wi-Fi once");
    return null;
  }

  async download(request) {
    const refused = await this.phone(request);
    if (refused) return refused;
    const body = await this.storage.get("snapshot");
    if (!body) return answer(404, "no snapshot yet");
    const stored = (await this.storage.get("stored")) ?? 0;
    return new Response(body, {
      status: 200,
      headers: { "Content-Type": "application/octet-stream", "Cache-Control": "no-store", "X-SentriPet-Stored": String(Math.floor(stored / 1000)) },
    });
  }

  async addDevice(request, id) {
    const refused = await this.phone(request);
    if (refused) return refused;
    const body = await readBody(request, LIMITS.deviceBytes);
    if (body === null) return answer(413, "too big");
    let d;
    try { d = JSON.parse(new TextDecoder().decode(body)); } catch { return answer(400, "not JSON"); }
    const kinds = Array.isArray(d?.kinds) ? d.kinds.filter((k) => KINDS.includes(k)) : KINDS;
    if (!PLATFORMS.includes(d?.platform) || typeof d.token !== "string" || !/^[A-Za-z0-9_:\-.]{8,4096}$/.test(d.token)) return answer(400, "platform or token");
    if (!pushReady(this.env, d.platform)) return answer(501, "this relay cannot send to " + d.platform);
    const devices = (await this.storage.get("devices")) ?? {};
    devices[id] = { platform: d.platform, token: d.token, kinds, at: this.now() };
    // at most five phones: the one not heard from longest goes
    const ids = Object.keys(devices).sort((a, b) => devices[a].at - devices[b].at);
    while (ids.length > LIMITS.devices) delete devices[ids.shift()];
    await this.storage.put("devices", devices);
    return answer(204);
  }

  async removeDevice(request, id) {
    const refused = await this.phone(request);
    if (refused) return refused;
    const devices = (await this.storage.get("devices")) ?? {};
    if (devices[id]) { delete devices[id]; await this.storage.put("devices", devices); }
    return answer(204);
  }

  /** True (and everything deleted) once the pass ran out. */
  async expired() {
    const expires = (await this.storage.get("expires")) ?? 0;
    if (this.now() < expires) return false;
    await this.storage.deleteAll();
    await this.storage.deleteAlarm();
    return true;
  }
}

function answer(status, text = "", headers = {}) {
  const init = { status, headers: { "Cache-Control": "no-store", ...headers } };
  if (status === 204 || !text) return new Response(null, init);
  init.headers["Content-Type"] = "text/plain; charset=utf-8";
  return new Response(text + "\n", init);
}

function tooSoon(ms) {
  return answer(429, "too soon", { "Retry-After": String(Math.max(1, Math.ceil(ms / 1000))) });
}

function bearer(request) {
  const h = request.headers.get("Authorization") ?? "";
  const m = /^Bearer\s+([A-Za-z0-9_-]{16,128})$/i.exec(h.trim());
  return m ? m[1] : null;
}

/** The body as bytes, or null when it is longer than [max] (also when Content-Length says so). */
async function readBody(request, max) {
  const declared = Number(request.headers.get("Content-Length") ?? "0");
  if (declared > max) return null;
  const body = new Uint8Array(await request.arrayBuffer());
  return body.length > max ? null : body;
}

/** 0x01 ‖ nonce (12) ‖ ciphertext ‖ tag (16): at least the version byte, the nonce and the tag. */
function sealed(body) {
  return body.length >= 29 && body[0] === 1;
}
