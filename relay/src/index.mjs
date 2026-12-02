// SentriPet's encrypted relay (#51), a Cloudflare Worker: "away from home" for the phone apps. Every channel (one per
// remote pass) is a Durable Object; this entry only routes. Format and requests: docs/phone-sync.md.

import { Channel } from "./channel.mjs";

export { Channel };

const CHANNEL = /^\/v1\/c\/([0-9a-f]{32})(?:\/|$)/;

export default {
  async fetch(request, env) {
    const url = new URL(request.url);
    if (url.pathname === "/" || url.pathname === "/v1") {
      return new Response("SentriPet relay: only sealed messages pass through here. https://github.com/daven55663/SentriPet-AI\n", {
        headers: { "Content-Type": "text/plain; charset=utf-8", "Cache-Control": "no-store" },
      });
    }
    const m = CHANNEL.exec(url.pathname);
    if (!m) return new Response("not found\n", { status: 404 });
    return env.CHANNELS.get(env.CHANNELS.idFromName(m[1])).fetch(request);
  },
};
