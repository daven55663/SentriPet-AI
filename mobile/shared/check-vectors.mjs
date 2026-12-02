// Checks mobile/shared/test-vectors.json with WebCrypto — an implementation independent of the desktop app's .NET
// code, and the same API the relay (Cloudflare Workers) will use. Run: node mobile/shared/check-vectors.mjs
//
// It is also a stand-in for the phone: with a pairing link it fetches the snapshot from the computer on the LAN and
// decrypts it, the way the apps will:
//   node mobile/shared/check-vectors.mjs --fetch "sentripet://pair?v=1&s=…&l=192.168.1.20:47292"
//
// Format: docs/phone-sync.md. Exit code = number of failures.

import { readFileSync } from "node:fs";
import { fileURLToPath } from "node:url";
import { dirname, join } from "node:path";

const subtle = (globalThis.crypto ?? (await import("node:crypto")).webcrypto).subtle;
const enc = new TextEncoder();
const dec = new TextDecoder();

const hex = (b) => [...new Uint8Array(b)].map((x) => x.toString(16).padStart(2, "0")).join("");
const fromHex = (s) => new Uint8Array(s.match(/../g).map((x) => parseInt(x, 16)));
const b64url = (b) => Buffer.from(b).toString("base64").replace(/=+$/, "").replace(/\+/g, "-").replace(/\//g, "_");
const fromB64url = (s) => new Uint8Array(Buffer.from(s.replace(/-/g, "+").replace(/_/g, "/"), "base64"));

/** HKDF-SHA256 with an empty salt (RFC 5869), as in PhoneCrypto. */
async function hkdf(secret, info, length) {
  const ikm = await subtle.importKey("raw", secret, "HKDF", false, ["deriveBits"]);
  const bits = await subtle.deriveBits({ name: "HKDF", hash: "SHA-256", salt: new Uint8Array(0), info: enc.encode(info) }, ikm, length * 8);
  return new Uint8Array(bits);
}

export async function derive(secret) {
  return {
    key: await hkdf(secret, "SentriPet phone v1 key", 32),
    channel: hex(await hkdf(secret, "SentriPet phone v1 channel", 16)),
    token: b64url(await hkdf(secret, "SentriPet phone v1 token", 32)),
  };
}

/** 0x01 ‖ nonce (12) ‖ ciphertext ‖ tag (16), the first byte authenticated as associated data. */
export async function seal(key, plaintext, nonce) {
  const k = await subtle.importKey("raw", key, "AES-GCM", false, ["encrypt"]);
  const ct = new Uint8Array(await subtle.encrypt({ name: "AES-GCM", iv: nonce, additionalData: new Uint8Array([1]), tagLength: 128 }, k, plaintext));
  const out = new Uint8Array(1 + 12 + ct.length);
  out[0] = 1;
  out.set(nonce, 1);
  out.set(ct, 13);
  return out;
}

/** The plaintext, or null when it is not ours. */
export async function open(key, envelope) {
  if (envelope.length < 1 + 12 + 16 || envelope[0] !== 1) return null;
  const k = await subtle.importKey("raw", key, "AES-GCM", false, ["decrypt"]);
  try {
    return new Uint8Array(await subtle.decrypt({ name: "AES-GCM", iv: envelope.slice(1, 13), additionalData: new Uint8Array([1]), tagLength: 128 }, k, envelope.slice(13)));
  } catch {
    return null;
  }
}

function parseLink(link) {
  const prefix = "sentripet://pair?";
  if (!link.startsWith(prefix)) return null;
  const p = Object.fromEntries(link.slice(prefix.length).split("&").map((kv) => {
    const i = kv.indexOf("=");
    return [kv.slice(0, i), decodeURIComponent(kv.slice(i + 1))];
  }));
  return { version: Number(p.v), secret: fromB64url(p.s), name: p.n ?? null, lan: p.l ? p.l.split(",") : [] };
}

async function checkVectors() {
  const here = dirname(fileURLToPath(import.meta.url));
  const v = JSON.parse(readFileSync(join(here, "test-vectors.json"), "utf8"));
  let failed = 0, passed = 0;
  const check = (name, ok, detail = "") => {
    if (ok) passed++; else failed++;
    console.log(`${ok ? "PASS" : "FAIL"} ${name}${detail ? "  — " + detail : ""}`);
  };

  const secret = fromB64url(v.secret);
  const d = await derive(secret);
  check("key (HKDF-SHA256)", hex(d.key) === v.key, hex(d.key));
  check("channel", d.channel === v.channel, d.channel);
  check("token", d.token === v.token, d.token);
  for (const s of v.sealed) {
    const sealed = await seal(d.key, enc.encode(s.plaintext), fromHex(s.nonce));
    const opened = await open(d.key, fromB64url(s.envelope));
    check(`seal and open: ${JSON.stringify(s.plaintext.slice(0, 24))}`, b64url(sealed) === s.envelope && opened !== null && dec.decode(opened) === s.plaintext);
  }
  for (const r of v.rejected) check(`rejected: ${r.why}`, (await open(d.key, fromB64url(r.envelope))) === null);
  const p = parseLink(v.pairing.link);
  check("pairing link", p && p.version === 1 && b64url(p.secret) === v.secret && p.name === v.pairing.name && p.lan.join() === v.pairing.lan.join());
  const snap = JSON.parse(v.sealed.at(-1).plaintext);
  check("the sealed snapshot is the example", snap.format === "sentripet-phone" && snap.version === 1 && JSON.stringify(snap) === JSON.stringify(v.snapshotExample));
  console.log(`${failed === 0 ? "ALL PASS" : failed + " FAILED"}  (${passed} passed, ${failed} failed)`);
  return failed;
}

async function fetchSnapshot(link) {
  const p = parseLink(link);
  if (!p) throw new Error("not a pairing link");
  const d = await derive(p.secret);
  for (const addr of p.lan) {
    try {
      const r = await fetch(`http://${addr}/sentripet/v1/snapshot`, { headers: { Authorization: `Bearer ${d.token}` }, signal: AbortSignal.timeout(4000) });
      if (r.status !== 200) { console.log(`${addr}: HTTP ${r.status}`); continue; }
      const plain = await open(d.key, new Uint8Array(await r.arrayBuffer()));
      if (!plain) { console.log(`${addr}: cannot decrypt (paired with another key?)`); continue; }
      const s = JSON.parse(dec.decode(plain));
      console.log(`${addr}: snapshot ${s.format} v${s.version} from SentriPet ${s.appVersion}, updated ${s.updatedAt}`);
      for (const pv of s.providers) console.log(`  ${pv.name}: ${pv.remaining ?? "—"}% left${pv.plan ? " (" + pv.plan + ")" : ""}`);
      return 0;
    } catch (e) {
      console.log(`${addr}: ${e.message}`);
    }
  }
  return 1;
}

const i = process.argv.indexOf("--fetch");
process.exitCode = i >= 0 ? await fetchSnapshot(process.argv[i + 1] ?? "") : await checkVectors();
