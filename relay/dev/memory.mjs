// An in-memory stand-in for Cloudflare's Durable Objects, for the tests and the local relay (dev.mjs): the same
// storage calls the relay makes (get, put, delete, deleteAll, setAlarm, deleteAlarm), alarms on a timer.

import { Channel } from "../src/channel.mjs";

export class MemoryStorage {
  constructor(onAlarm) {
    this.map = new Map();
    this.alarmAt = null;
    this.timer = null;
    this.onAlarm = onAlarm;
  }
  async get(key) { return structuredClone(this.map.get(key)); }
  async put(key, value) { this.map.set(key, structuredClone(value)); }
  async delete(key) { return this.map.delete(key); }
  async deleteAll() { this.map.clear(); }
  async setAlarm(ms) {
    this.alarmAt = ms;
    if (this.timer) clearTimeout(this.timer);
    if (!this.onAlarm) return;
    const wait = Math.min(Math.max(0, ms - Date.now()), 2 ** 31 - 1);
    this.timer = setTimeout(() => { this.alarmAt = null; this.onAlarm(); }, wait);
    this.timer.unref?.();
  }
  async getAlarm() { return this.alarmAt; }
  async deleteAlarm() {
    this.alarmAt = null;
    if (this.timer) clearTimeout(this.timer);
    this.timer = null;
  }
}

/** The CHANNELS binding: one Channel per name, as Cloudflare does. `deps` go to every Channel (now, push). */
export class MemoryNamespace {
  constructor(env, deps = {}) {
    this.env = env;
    this.deps = deps;
    this.objects = new Map();
  }
  idFromName(name) { return name; }
  get(id) {
    if (!this.objects.has(id)) {
      let channel;
      const storage = new MemoryStorage(() => channel.alarm());
      channel = new Channel({ storage }, this.env, this.deps);
      this.objects.set(id, channel);
    }
    return this.objects.get(id);
  }
}
