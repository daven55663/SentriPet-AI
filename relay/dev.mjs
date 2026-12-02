// The relay on this computer, for trying the apps and for CI: the same code as on Cloudflare, with the storage in
// memory and notifications collected instead of sent (GET /dev/pushes lists them, newest last).
//
//   node relay/dev.mjs [port] [host]        (default 8787 on 127.0.0.1)
//
// The desktop app takes it as its relay with "phoneRelay": "http://127.0.0.1:8787" in settings.json (plain http is
// allowed only on this computer).

import { createServer } from "node:http";
import worker from "./src/index.mjs";
import { MemoryNamespace } from "./dev/memory.mjs";

const port = Number(process.argv[2] ?? 8787);
const host = process.argv[3] ?? "127.0.0.1";
const pushes = [];
// the platforms the apps register; the pushes are only collected
const env = { APNS_KEY: "dev", APNS_KEY_ID: "dev", APNS_TEAM_ID: "dev", APNS_TOPIC: "dev", FCM_SERVICE_ACCOUNT: "{}" };
env.CHANNELS = new MemoryNamespace(env, {
  push: async (_env, device, sp, kind) => {
    pushes.push({ at: new Date().toISOString(), platform: device.platform, token: device.token, kind, sp });
    console.log(`push ${kind} to ${device.platform} ${device.token.slice(0, 12)}…`);
    return "ok";
  },
});

createServer(async (req, res) => {
  try {
    const url = `http://${req.headers.host ?? host + ":" + port}${req.url}`;
    if (req.method === "GET" && req.url === "/dev/pushes") {
      res.writeHead(200, { "Content-Type": "application/json" });
      res.end(JSON.stringify(pushes));
      return;
    }
    const chunks = [];
    for await (const c of req) chunks.push(c);
    const body = chunks.length ? Buffer.concat(chunks) : undefined;
    const headers = Object.fromEntries(Object.entries(req.headers).filter(([k]) => !["host", "connection", "keep-alive", "transfer-encoding", "content-length"].includes(k)));
    const request = new Request(url, { method: req.method, headers, body: req.method === "GET" || req.method === "HEAD" ? undefined : body });
    const response = await worker.fetch(request, env);
    res.writeHead(response.status, Object.fromEntries(response.headers));
    res.end(Buffer.from(await response.arrayBuffer()));
    console.log(`${req.method} ${req.url} ${response.status}`);
  } catch (e) {
    res.writeHead(500);
    res.end(String(e));
  }
}).listen(port, host, () => console.log(`SentriPet relay on http://${host}:${port}`));
