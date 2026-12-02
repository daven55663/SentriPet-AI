// Push notifications (docs/phone-sync.md, "Notifications"): the relay hands the sealed bytes to Apple's push service
// (APNs) or Firebase Cloud Messaging (FCM) as they are; the phone opens them and writes the text itself.
//
// Credentials are Worker secrets, set by whoever runs the relay:
//   APNS_KEY       the .p8 key from the Apple Developer account (Keys → Apple Push Notifications service)
//   APNS_KEY_ID    its key id
//   APNS_TEAM_ID   the team id
//   APNS_TOPIC     the app's bundle id (a plain variable in wrangler.toml)
//   FCM_SERVICE_ACCOUNT  the Firebase project's service-account key, the whole JSON file
// Without them the relay still keeps snapshots; registering a phone for that platform answers 501.

import { b64url, pemBytes } from "./util.mjs";

const enc = new TextEncoder();

/** Can this relay send to the platform? */
export function pushReady(env, platform) {
  if (platform === "apns" || platform === "apns-dev") return Boolean(env.APNS_KEY && env.APNS_KEY_ID && env.APNS_TEAM_ID && env.APNS_TOPIC);
  if (platform === "fcm") return Boolean(env.FCM_SERVICE_ACCOUNT);
  return false;
}

/**
 * Sends one notification. "ok", "gone" (the phone's token is no longer valid: forget it) or "failed".
 * @param device {platform, token}
 * @param sp     the sealed notification, base64url
 * @param kind   done, waiting or permission (APNs groups by it)
 */
export async function sendPush(env, device, sp, kind, fetchFn = fetch) {
  if (device.platform === "fcm") return sendFcm(env, device, sp, kind, fetchFn);
  return sendApns(env, device, sp, kind, fetchFn);
}

// ---------------------------------------------------------------------------------------------------------- APNs

const jwtCache = new Map();   // key id → { token, at }

/** The provider token: a JWT signed with the .p8 key (ES256), good for an hour; made again after 50 minutes. */
export async function apnsToken(env, now = Date.now()) {
  const cached = jwtCache.get(env.APNS_KEY_ID);
  if (cached && now - cached.at < 50 * 60 * 1000) return cached.token;
  const key = await crypto.subtle.importKey("pkcs8", pemBytes(env.APNS_KEY), { name: "ECDSA", namedCurve: "P-256" }, false, ["sign"]);
  const head = b64url(JSON.stringify({ alg: "ES256", kid: env.APNS_KEY_ID }));
  const claims = b64url(JSON.stringify({ iss: env.APNS_TEAM_ID, iat: Math.floor(now / 1000) }));
  // WebCrypto's ECDSA signature is already r ‖ s, the form JWS wants
  const sig = await crypto.subtle.sign({ name: "ECDSA", hash: "SHA-256" }, key, enc.encode(`${head}.${claims}`));
  const token = `${head}.${claims}.${b64url(sig)}`;
  jwtCache.set(env.APNS_KEY_ID, { token, at: now });
  return token;
}

/** What APNs gets: a visible fallback text (the app's own localized strings), mutable-content so the notification
 *  service extension can open `sp` and write the real text, and the kind for grouping. */
export function apnsPayload(sp, kind) {
  return {
    aps: {
      alert: { "title-loc-key": "push_title", "loc-key": "push_fallback" },
      "mutable-content": 1,
      sound: "default",
      "thread-id": kind,
    },
    sp,
    kind,
  };
}

async function sendApns(env, device, sp, kind, fetchFn) {
  const host = device.platform === "apns-dev" ? "https://api.sandbox.push.apple.com" : "https://api.push.apple.com";
  const res = await fetchFn(`${host}/3/device/${device.token}`, {
    method: "POST",
    headers: {
      authorization: `bearer ${await apnsToken(env)}`,
      "apns-topic": env.APNS_TOPIC,
      "apns-push-type": "alert",
      "apns-priority": "10",
      "apns-expiration": String(Math.floor(Date.now() / 1000) + 3600),
      "content-type": "application/json",
    },
    body: JSON.stringify(apnsPayload(sp, kind)),
  });
  if (res.status === 200) return "ok";
  if (res.status === 410) return "gone";
  if (res.status === 400) {
    const reason = await res.json().then((j) => j.reason).catch(() => "");
    if (reason === "BadDeviceToken" || reason === "DeviceTokenNotForTopic") return "gone";
  }
  return "failed";
}

// ----------------------------------------------------------------------------------------------------------- FCM

const accessCache = new Map();   // client email → { token, until }

/** An OAuth access token for FCM from the service account (a JWT signed RS256, exchanged at Google's token URL). */
export async function fcmAccess(account, fetchFn = fetch, now = Date.now()) {
  const cached = accessCache.get(account.client_email);
  if (cached && now < cached.until) return cached.token;
  const key = await crypto.subtle.importKey("pkcs8", pemBytes(account.private_key), { name: "RSASSA-PKCS1-v1_5", hash: "SHA-256" }, false, ["sign"]);
  const iat = Math.floor(now / 1000);
  const audience = account.token_uri || "https://oauth2.googleapis.com/token";
  const head = b64url(JSON.stringify({ alg: "RS256", typ: "JWT" }));
  const claims = b64url(JSON.stringify({ iss: account.client_email, scope: "https://www.googleapis.com/auth/firebase.messaging", aud: audience, iat, exp: iat + 3600 }));
  const sig = await crypto.subtle.sign("RSASSA-PKCS1-v1_5", key, enc.encode(`${head}.${claims}`));
  const res = await fetchFn(audience, {
    method: "POST",
    headers: { "content-type": "application/x-www-form-urlencoded" },
    body: `grant_type=${encodeURIComponent("urn:ietf:params:oauth:grant-type:jwt-bearer")}&assertion=${head}.${claims}.${b64url(sig)}`,
  });
  if (!res.ok) throw new Error("FCM token: HTTP " + res.status);
  const j = await res.json();
  accessCache.set(account.client_email, { token: j.access_token, until: now + Math.max(60, (j.expires_in ?? 3600) - 600) * 1000 });
  return j.access_token;
}

/** A data message (no text of its own): the app opens `sp` and shows the notification. */
export function fcmMessage(token, sp, kind) {
  return { message: { token, data: { sp, kind }, android: { priority: "HIGH", ttl: "3600s" } } };
}

async function sendFcm(env, device, sp, kind, fetchFn) {
  const account = JSON.parse(env.FCM_SERVICE_ACCOUNT);
  const res = await fetchFn(`https://fcm.googleapis.com/v1/projects/${account.project_id}/messages:send`, {
    method: "POST",
    headers: { authorization: `Bearer ${await fcmAccess(account, fetchFn)}`, "content-type": "application/json" },
    body: JSON.stringify(fcmMessage(device.token, sp, kind)),
  });
  if (res.ok) return "ok";
  if (res.status === 404) return "gone";
  if (res.status === 400) {
    const status = await res.json().then((j) => j.error?.details?.map((d) => d.errorCode).join() || j.error?.status).catch(() => "");
    if (/UNREGISTERED|INVALID_ARGUMENT/.test(status ?? "")) return "gone";
  }
  return "failed";
}
