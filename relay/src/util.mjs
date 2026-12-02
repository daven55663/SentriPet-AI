// Small helpers shared by the relay's parts. Only Web APIs (WebCrypto, TextEncoder): the same code runs on Cloudflare
// Workers and in Node (the tests and the local relay).

const enc = new TextEncoder();

/** SHA-256 of a text, lowercase hex. */
export async function sha256hex(text) {
  const digest = await crypto.subtle.digest("SHA-256", enc.encode(text));
  return [...new Uint8Array(digest)].map((b) => b.toString(16).padStart(2, "0")).join("");
}

/** Compares two texts in time that does not depend on where they differ. */
export function sameText(a, b) {
  if (typeof a !== "string" || typeof b !== "string" || a.length !== b.length) return false;
  let diff = 0;
  for (let i = 0; i < a.length; i++) diff |= a.charCodeAt(i) ^ b.charCodeAt(i);
  return diff === 0;
}

/** base64url without padding of bytes or a text. */
export function b64url(data) {
  const bytes = typeof data === "string" ? enc.encode(data) : new Uint8Array(data);
  let s = "";
  for (const b of bytes) s += String.fromCharCode(b);
  return btoa(s).replace(/=+$/, "").replace(/\+/g, "-").replace(/\//g, "_");
}

/** The DER bytes of a PEM private key ("-----BEGIN PRIVATE KEY-----", PKCS #8, as Apple's .p8 and Google's key files). */
export function pemBytes(pem) {
  const body = String(pem).replace(/-----[A-Z ]+-----/g, "").replace(/\\n/g, "").replace(/\s+/g, "");
  const raw = atob(body);
  const out = new Uint8Array(raw.length);
  for (let i = 0; i < raw.length; i++) out[i] = raw.charCodeAt(i);
  return out;
}
