using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;

namespace SentriPet
{
    /// <summary>Phone sync on the computer (3.0, #48): snapshot, encryption, pairing, QR code and the LAN server.</summary>
    static class PhoneTests
    {
        public static void Run(TestKit t)
        {
            t.Section("手機同步（#48）：用量快照、加密、配對、QR code、區網服務");
            t.Run("Snapshot", () => Snapshot(t));
            t.Run("Crypto", () => Crypto(t));
            t.Run("Vectors", () => Vectors(t));
            t.Run("Pairing", () => Pairing(t));
            t.Run("QR code", () => Qr(t));
            t.Run("Server routes", () => Routes(t));
            t.Run("Server socket", () => Socket(t));
        }

        static readonly DateTime Now = new DateTime(2026, 12, 2, 8, 0, 0, DateTimeKind.Utc);

        /// <summary>The fixed secret of the test vectors: bytes 0x00…0x1f.</summary>
        static byte[] FixedSecret { get { return Enumerable.Range(0, 32).Select(i => (byte)i).ToArray(); } }

        /// <summary>The fixed remote pass of the test vectors (#51): bytes 0x20…0x3f.</summary>
        static byte[] FixedPass { get { return Enumerable.Range(32, 32).Select(i => (byte)i).ToArray(); } }

        const string ExampleNotification = "{\"provider\":\"claude\",\"name\":\"Claude\",\"kind\":\"done\",\"at\":\"2026-12-02T07:59:00Z\",\"seconds\":61}";

        internal static List<ProviderView> Views(double claudeLeft)
        {
            var five = new Meter { Key = "five_hour", Label = "5 小時", ShortLabel = "5h", Used = 100 - claudeLeft, WindowMinutes = 300, ResetsAt = Now.AddMinutes(133), UsedApprox = true };
            var week = new Meter { Key = "seven_day", Label = "每週", ShortLabel = "週", Used = 38.04, WindowMinutes = 10080, ResetsAt = Now.AddDays(3), ResetApprox = true };
            var credits = new ResetCreditInfo { Available = 2, HasDetails = true, ObservedAt = Now };
            credits.Credits.Add(new ResetCredit { Title = "secret title", ExpiresAt = Now.AddDays(10) });
            credits.Credits.Add(new ResetCredit { ExpiresAt = Now.AddDays(20) });
            var claude = new ProviderView
            {
                Id = "claude", Name = "Claude", Color = Rgba.Hex("#D97757"), Plan = "Max 5x", HasData = true, Active = true,
                Meters = new List<Meter> { five, week }, Remaining = Math.Min(five.Remaining, week.Remaining), Mood = ProviderView.MoodFor(claudeLeft),
                Snap = new Snapshot { ObservedAt = Now.AddMinutes(-3), ResetCredits = credits },
                StatusText = "C:\\Users\\someone\\project", Error = null,
            };
            var copilot = new ProviderView { Id = "copilot", Name = "Copilot", Color = Rgba.Hex("#8B5CF6"), Error = "someone@example.com is not signed in", Mood = Mood.Unknown };
            return new List<ProviderView> { claude, copilot };
        }

        static List<AgentEvent> Events()
        {
            var list = new List<AgentEvent>();
            for (int i = 0; i < 12; i++)
                list.Add(new AgentEvent { Source = i % 2 == 0 ? "claude" : "codex", Kind = i == 0 ? AgentEvent.Waiting : AgentEvent.Done, At = Now.AddMinutes(-i), Seconds = i == 0 ? -1 : 61.4 * i, Project = "my-secret-project" });
            return list;
        }

        static void Snapshot(TestKit t)
        {
            var lan = new List<string> { "192.168.1.20:47292" };
            string text = Json.Serialize(PhoneSnapshot.Build(Views(58.26), Events(), lan, Now), false);
            var o = Json.Obj(Json.Parse(text));
            t.Check("格式名稱與版本號", Json.Str(Json.Get(o, "format")) == "sentripet-phone" && Json.Num(Json.Get(o, "version")) == 1);
            t.Equal("更新時間（UTC）", "2026-12-02T08:00:00Z", Json.Str(Json.Get(o, "updatedAt")));
            t.Equal("附上這台電腦現在的區網位址（電腦換了 IP，手機下次就知道）", "192.168.1.20:47292", Json.Str(Json.Arr(Json.Get(o, "lan"))[0]));
            var ps = Json.Arr(Json.Get(o, "providers"));
            var c = Json.Obj(ps[0]);
            t.Equal("id、名稱、顏色、方案", "claude|Claude|#D97757|Max 5x",
                    Json.Str(Json.Get(c, "id")) + "|" + Json.Str(Json.Get(c, "name")) + "|" + Json.Str(Json.Get(c, "color")) + "|" + Json.Str(Json.Get(c, "plan")));
            var five = Json.Obj(Json.Arr(Json.Get(c, "meters"))[0]);
            t.Check("各額度的剩餘 %、重置時間、是否推算", Json.Num(Json.Get(five, "remaining")) == 58.3 && Json.Str(Json.Get(five, "resetsAt")) == "2026-12-02T10:13:00Z" &&
                                                     Json.Bool(Json.Get(five, "estimated")) == true && Json.Num(Json.Get(five, "windowMinutes")) == 300);
            var rc = Json.Obj(Json.Get(c, "resetCredits"));
            t.Check("重置券只有張數與最早到期日", Json.Num(Json.Get(rc, "available")) == 2 && Json.Str(Json.Get(rc, "nextExpiry")) == "2026-12-12T08:00:00Z" &&
                                                Json.Get(rc, "credits") == null);
            t.Check("不含狀態文字、錯誤訊息（可能有路徑或電子郵件）、重置券名稱", !text.Contains("someone") && !text.Contains("secret title") &&
                                                                        Json.Get(c, "status") == null && Json.Get(Json.Obj(ps[1]), "error") == null);
            var ev = Json.Arr(Json.Get(o, "events"));
            t.Equal("最近的做完／等待，最多 " + PhoneSnapshot.MaxEvents + " 筆", PhoneSnapshot.MaxEvents, ev.Count);
            var e0 = Json.Obj(ev[0]);
            t.Check("最新的在前：哪個 AI、做完或等待、時間", Json.Str(Json.Get(e0, "provider")) == "claude" && Json.Str(Json.Get(e0, "kind")) == "waiting" &&
                                                          Json.Str(Json.Get(e0, "at")) == "2026-12-02T08:00:00Z" && Json.Get(e0, "seconds") == null);
            t.Equal("做完：花了幾秒", 61.0, Json.Num(Json.Get(Json.Obj(ev[1]), "seconds")));
            t.Check("不含資料夾名稱", !text.Contains("my-secret-project"));
            var empty = Json.Obj(Json.Parse(Json.Serialize(PhoneSnapshot.Build(new List<ProviderView>(), null, null, Now), false)));
            t.Check("還沒有任何 AI：空陣列", Json.Arr(Json.Get(empty, "providers")).Count == 0 && Json.Arr(Json.Get(empty, "events")).Count == 0 && Json.Arr(Json.Get(empty, "lan")).Count == 0);
        }

        static void Crypto(TestKit t)
        {
            var secret = PhoneCrypto.NewSecret();
            t.Equal("配對金鑰 32 位元組", 32, secret.Length);
            t.Check("每次都不一樣", !secret.SequenceEqual(PhoneCrypto.NewSecret()));
            var key = PhoneCrypto.Key(secret);
            t.Check("加密金鑰、頻道、權杖彼此不同，也不是配對金鑰本身",
                    key.Length == 32 && !key.SequenceEqual(secret) && PhoneCrypto.Channel(secret).Length == 32 && PhoneCrypto.Token(secret).Length == 43 &&
                    PhoneCrypto.Token(secret) != PhoneCrypto.B64Url(key));
            var msg = Encoding.UTF8.GetBytes("{\"hello\":\"手機\"}");
            var sealed1 = PhoneCrypto.Seal(key, msg);
            var sealed2 = PhoneCrypto.Seal(key, msg);
            t.Check("密文格式：版本 1、12 位元組 nonce、16 位元組 tag", sealed1[0] == 1 && sealed1.Length == 1 + 12 + msg.Length + 16);
            t.Check("同樣的內容每次密文都不同（隨機 nonce）", !sealed1.SequenceEqual(sealed2));
            t.Check("解得開", PhoneCrypto.Open(key, sealed1) != null && PhoneCrypto.Open(key, sealed1).SequenceEqual(msg));
            var bad = (byte[])sealed1.Clone();
            bad[20] ^= 1;
            t.Check("途中被改過：解不開", PhoneCrypto.Open(key, bad) == null);
            t.Check("別的金鑰：解不開", PhoneCrypto.Open(PhoneCrypto.Key(PhoneCrypto.NewSecret()), sealed1) == null);
            var v2 = (byte[])sealed1.Clone();
            v2[0] = 2;
            t.Check("不認得的版本、太短、空的：解不開（不會當掉）", PhoneCrypto.Open(key, v2) == null && PhoneCrypto.Open(key, new byte[10]) == null && PhoneCrypto.Open(key, null) == null);
            t.Check("權杖比對", PhoneCrypto.SameToken("abc", "abc") && !PhoneCrypto.SameToken("abc", "abd") && !PhoneCrypto.SameToken("abc", "ab") && !PhoneCrypto.SameToken(null, "a"));
            t.Check("base64url 來回", PhoneCrypto.FromB64Url(PhoneCrypto.B64Url(secret)).SequenceEqual(secret) && PhoneCrypto.FromB64Url("%%%") == null);
        }

        // ------------------------------------------------------------------ shared test vectors

        /// <summary>
        /// mobile/shared/test-vectors.json: what the desktop, the phone apps and the relay must all agree on. The C#
        /// side checks it here; mobile/shared/check-vectors.mjs checks it again with WebCrypto (an independent
        /// implementation). SENTRIPET_WRITE_VECTORS=1 writes the file anew (only when the format changes).
        /// </summary>
        static void Vectors(TestKit t)
        {
            string file = RepoFile(Path.Combine("mobile", "shared", "test-vectors.json"));
            if (Environment.GetEnvironmentVariable("SENTRIPET_WRITE_VECTORS") == "1" && file == null)
                file = Path.Combine(RepoRoot() ?? ".", "mobile", "shared", "test-vectors.json");
            if (Environment.GetEnvironmentVariable("SENTRIPET_WRITE_VECTORS") == "1")
            {
                Directory.CreateDirectory(Path.GetDirectoryName(file));
                File.WriteAllText(file, Json.Serialize(MakeVectors(), true) + "\n", new UTF8Encoding(false));
            }
            if (file == null) { t.Skip("共用測試資料", "找不到 mobile/shared/test-vectors.json（不在儲存庫裡執行）"); return; }
            var v = Json.Obj(Json.Parse(File.ReadAllText(file, Encoding.UTF8)));
            var secret = PhoneCrypto.FromB64Url(Json.Str(Json.Get(v, "secret")));
            t.Check("測試資料的配對金鑰", secret != null && secret.SequenceEqual(FixedSecret));
            var key = PhoneCrypto.Key(secret);
            t.Equal("推導出的加密金鑰相同", Json.Str(Json.Get(v, "key")), Convert.ToHexString(key).ToLowerInvariant());
            t.Equal("推導出的頻道相同", Json.Str(Json.Get(v, "channel")), PhoneCrypto.Channel(secret));
            t.Equal("推導出的權杖相同", Json.Str(Json.Get(v, "token")), PhoneCrypto.Token(secret));
            int ok = 0, n = 0;
            foreach (var x in Json.Arr(Json.Get(v, "sealed")))
            {
                n++;
                var nonce = Convert.FromHexString(Json.Str(Json.Get(x, "nonce")));
                var pt = Encoding.UTF8.GetBytes(Json.Str(Json.Get(x, "plaintext")));
                string expected = Json.Str(Json.Get(x, "envelope"));
                var opened = PhoneCrypto.Open(key, PhoneCrypto.FromB64Url(expected));
                if (PhoneCrypto.B64Url(PhoneCrypto.Seal(key, pt, nonce)) == expected && opened != null && opened.SequenceEqual(pt)) ok++;
            }
            t.Check("每一筆加密結果都相同、也解得開", n >= 3 && ok == n, ok + "/" + n);
            int rejected = 0, rn = 0;
            foreach (var x in Json.Arr(Json.Get(v, "rejected")))
            {
                rn++;
                if (PhoneCrypto.Open(key, PhoneCrypto.FromB64Url(Json.Str(Json.Get(x, "envelope"))) ?? new byte[0]) == null) rejected++;
            }
            t.Check("該拒絕的都拒絕", rn >= 4 && rejected == rn, rejected + "/" + rn);
            var pairing = Json.Obj(Json.Get(v, "pairing"));
            var lan = Json.Arr(Json.Get(pairing, "lan")).Cast<object>().Select(x => Json.Str(x)).ToList();
            t.Equal("配對連結相同", Json.Str(Json.Get(pairing, "link")), PhonePairing.Link(secret, Json.Str(Json.Get(pairing, "name")), lan));
            // the example snapshot has every field the app writes now (new fields go into the example too)
            var example = Json.Obj(Json.Get(v, "snapshotExample"));
            var now = Json.Obj(Json.Parse(Json.Serialize(PhoneSnapshot.Build(Views(58.26), Events(), new List<string> { "192.168.1.20:47292" }, Now), false)));
            string missing = string.Join(", ", Keys(now).Except(Keys(example)));
            t.Check("範例快照涵蓋目前所有欄位", missing.Length == 0, missing.Length == 0 ? null : "missing: " + missing);
            var exampleRemote = Json.Obj(Json.Get(example, "remote"));
            t.Check("範例快照有 remote（同一個 Wi-Fi 才有的通行證）", exampleRemote != null && Json.Str(Json.Get(exampleRemote, "pass")) == PhoneCrypto.B64Url(FixedPass)
                && Json.Num(Json.Get(exampleRemote, "days")) == RemotePass.Days);

            // the remote pass (#51): its four values, the token hash and a sealed notification
            var r = Json.Obj(Json.Get(v, "remote"));
            var pass = r != null ? PhoneCrypto.FromB64Url(Json.Str(Json.Get(r, "pass"))) : null;
            t.Check("測試資料的遠端通行證", pass != null && pass.SequenceEqual(FixedPass));
            if (pass == null) return;
            var rp = new RemotePass(pass);
            t.Equal("中繼金鑰相同", Json.Str(Json.Get(r, "relayKey")), Convert.ToHexString(rp.Key).ToLowerInvariant());
            t.Equal("中繼頻道相同", Json.Str(Json.Get(r, "relayChannel")), rp.Channel);
            t.Equal("讀取權杖相同", Json.Str(Json.Get(r, "readToken")), rp.Read);
            t.Equal("寫入權杖相同", Json.Str(Json.Get(r, "writeToken")), rp.Write);
            t.Equal("讀取權杖的雜湊相同", Json.Str(Json.Get(r, "readHash")), rp.ReadHash);
            var note = Json.Obj(Json.Get(r, "notification"));
            var noteNonce = Convert.FromHexString(Json.Str(Json.Get(note, "nonce")));
            var notePlain = Encoding.UTF8.GetBytes(Json.Str(Json.Get(note, "plaintext")));
            t.Equal("加密後的推播相同", Json.Str(Json.Get(note, "envelope")), PhoneCrypto.B64Url(PhoneCrypto.Seal(rp.Key, notePlain, noteNonce)));
        }

        static IEnumerable<string> Keys(Dictionary<string, object> o)
        {
            var result = new List<string>();
            foreach (var kv in o)
            {
                result.Add(kv.Key);
                var arr = kv.Value as List<object>;
                var first = arr != null && arr.Count > 0 ? arr[0] as Dictionary<string, object> : kv.Value as Dictionary<string, object>;
                if (first != null) result.AddRange(Keys(first).Select(k => kv.Key + "." + k));
            }
            return result.Distinct();
        }

        static Dictionary<string, object> MakeVectors()
        {
            var secret = FixedSecret;
            var key = PhoneCrypto.Key(secret);
            Func<int, byte[]> nonce = seed => Enumerable.Range(0, 12).Select(i => (byte)(seed * 16 + i)).ToArray();
            var snap = PhoneSnapshot.Build(Views(58.26), Events(), new List<string> { "192.168.1.20:47292" }, Now);
            snap["appVersion"] = "3.0.0";
            snap["language"] = "en";
            snap["remote"] = new Dictionary<string, object> { { "pass", PhoneCrypto.B64Url(FixedPass) }, { "relay", "https://relay.example.com" }, { "days", RemotePass.Days } };
            var rp = new RemotePass(FixedPass);
            string snapText = Json.Serialize(snap, false);
            var plain = new[] { "", "{\"hello\":\"phone\"}", "中文與 emoji ✦", snapText };
            var sealedList = new List<object>();
            for (int i = 0; i < plain.Length; i++)
                sealedList.Add(new Dictionary<string, object>
                {
                    { "nonce", Convert.ToHexString(nonce(i + 1)).ToLowerInvariant() },
                    { "plaintext", plain[i] },
                    { "envelope", PhoneCrypto.B64Url(PhoneCrypto.Seal(key, Encoding.UTF8.GetBytes(plain[i]), nonce(i + 1))) },
                });
            var good = PhoneCrypto.Seal(key, Encoding.UTF8.GetBytes("{\"hello\":\"phone\"}"), nonce(9));
            Func<Action<byte[]>, byte[]> changed = f => { var b = (byte[])good.Clone(); f(b); return b; };
            var otherKey = PhoneCrypto.Key(Enumerable.Range(0, 32).Select(i => (byte)(255 - i)).ToArray());
            var rejected = new List<object>
            {
                Rejected("a ciphertext byte changed", changed(b => b[13] ^= 0x01)),
                Rejected("the tag changed", changed(b => b[b.Length - 1] ^= 0x80)),
                Rejected("the nonce changed", changed(b => b[1] ^= 0x01)),
                Rejected("unknown version byte 2", changed(b => b[0] = 2)),
                Rejected("sealed with another key", PhoneCrypto.Seal(otherKey, Encoding.UTF8.GetBytes("{\"hello\":\"phone\"}"), nonce(9))),
                Rejected("too short", good.Take(20).ToArray()),
            };
            var lan = new List<string> { "192.168.1.20:47292", "10.0.0.7:47292" };
            return new Dictionary<string, object>
            {
                { "about", "Test vectors for SentriPet phone sync (docs/phone-sync.md). The desktop app (C#), the phone apps (Swift, Kotlin) and the relay must all get these results. Binary values are lowercase hex (key, channel, nonce, hash) or base64url without padding (secret, pass, token, envelope). \"remote\" is the remote pass of away from home (#51): its values come from the pass by HKDF-SHA256 like the pairing secret's; readHash is the SHA-256 of the read token's ASCII text." },
                { "version", 1 },
                { "secret", PhoneCrypto.B64Url(secret) },
                { "key", Convert.ToHexString(key).ToLowerInvariant() },
                { "channel", PhoneCrypto.Channel(secret) },
                { "token", PhoneCrypto.Token(secret) },
                { "sealed", sealedList },
                { "rejected", rejected },
                { "pairing", new Dictionary<string, object> { { "name", "Desk PC 書房" }, { "lan", lan.Cast<object>().ToList() }, { "link", PhonePairing.Link(secret, "Desk PC 書房", lan) } } },
                { "snapshotExample", snap },
                { "remote", new Dictionary<string, object>
                    {
                        { "pass", PhoneCrypto.B64Url(FixedPass) },
                        { "relayKey", Convert.ToHexString(rp.Key).ToLowerInvariant() },
                        { "relayChannel", rp.Channel },
                        { "readToken", rp.Read },
                        { "writeToken", rp.Write },
                        { "readHash", rp.ReadHash },
                        { "notification", new Dictionary<string, object>
                            {
                                { "nonce", Convert.ToHexString(nonce(12)).ToLowerInvariant() },
                                { "plaintext", ExampleNotification },
                                { "envelope", PhoneCrypto.B64Url(PhoneCrypto.Seal(rp.Key, Encoding.UTF8.GetBytes(ExampleNotification), nonce(12))) },
                            } },
                    } },
            };
        }

        static object Rejected(string why, byte[] envelope)
        {
            return new Dictionary<string, object> { { "why", why }, { "envelope", PhoneCrypto.B64Url(envelope) } };
        }

        static string RepoRoot()
        {
            foreach (var start in new[] { Directory.GetCurrentDirectory(), AppContext.BaseDirectory })
            {
                var d = new DirectoryInfo(start);
                for (int i = 0; d != null && i < 8; i++, d = d.Parent)
                    if (File.Exists(Path.Combine(d.FullName, "SentriPet.slnx"))) return d.FullName;
            }
            return null;
        }

        static string RepoFile(string rel)
        {
            string root = RepoRoot();
            string f = root != null ? Path.Combine(root, rel) : null;
            return f != null && File.Exists(f) ? f : null;
        }

        // ------------------------------------------------------------------ pairing

        static void Pairing(TestKit t)
        {
            var secret = PhoneCrypto.NewSecret();
            string link = PhonePairing.Link(secret, "Desk PC 書房", new List<string> { "192.168.1.20:47292", "10.0.0.7:47292" });
            t.Check("配對連結：sentripet://pair?v=1", link.StartsWith("sentripet://pair?v=1&s="));
            var p = PhonePairing.Parse(link);
            t.Check("手機讀得回配對金鑰、電腦名稱、區網位址", p != null && PhoneCrypto.FromB64Url(p["s"]).SequenceEqual(secret) && p["n"] == "Desk PC 書房" &&
                                                          p["l"] == "192.168.1.20:47292,10.0.0.7:47292");
            t.Check("不是配對連結：null", PhonePairing.Parse("https://example.com/?s=1") == null);
            t.Check("沒有區網位址、沒有名稱也可以", !PhonePairing.Link(secret, null, null).Contains("&l=") && !PhonePairing.Link(secret, "", new List<string>()).Contains("&n="));

            string file = Path.Combine(t.TempDir("phone"), "phone.json");
            var a = new PhonePairing(file).Load();
            t.Check("還沒配對", !a.Paired && !File.Exists(file));
            a.Renew(Now);
            var b = new PhonePairing(file).Load();
            t.Check("配對金鑰存在 phone.json（不在 settings.json）", b.Paired && b.Secret.SequenceEqual(a.Secret) && b.CreatedAt == Now && !File.Exists(file + ".tmp"));
            var old = a.Secret;
            a.Renew(Now.AddDays(1));
            t.Check("換新金鑰：和之前不同", !new PhonePairing(file).Load().Secret.SequenceEqual(old));
            File.WriteAllText(file, "{ broken");
            t.Check("phone.json 壞掉：當作還沒配對（不會當掉）", !new PhonePairing(file).Load().Paired);
            a.Forget();
            t.Check("忘掉：刪除檔案", !File.Exists(file) && !a.Paired);
        }

        // ------------------------------------------------------------------ QR code

        static void Qr(TestKit t)
        {
            t.Equal("1-M 放得下 14 位元組", 1, QrCode.Encode(new byte[14]).Version);
            t.Equal("15 位元組要用第 2 版", 2, QrCode.Encode(new byte[15]).Version);
            var q = QrCode.Encode(new string('x', 200));
            t.Check("200 位元組：第 10 版（57×57），超過 9 版改用 16 位元的長度欄位", q.Version == 10 && q.Size == 57, q.Version + " " + q.Size);
            t.Equal("第 40 版 L 最多 2953 位元組", 40, QrCode.Encode(new byte[2953], QrCode.Ecc.Low).Version);
            bool threw = false;
            try { QrCode.Encode(new byte[2954], QrCode.Ecc.Low); } catch (ArgumentException) { threw = true; }
            t.Check("再多就放不下：說清楚", threw);
            var link = QrCode.Encode(PhonePairing.Link(PhoneCrypto.NewSecret(), "DESKTOP-ABC1234", new List<string> { "192.168.100.200:47292", "10.10.10.10:47292", "172.20.30.40:47292" }));
            t.Check("配對連結（三個位址）不超過第 8 版，手機好掃", link.Version <= 8, "version " + link.Version);
            var h = QrCode.Encode("https://github.com/daven55663/SentriPet-AI");
            t.Check("三個角有定位圖形", h[0, 0] && h[6, 6] && !h[7, 7] && h[h.Size - 1, 0] && h[0, h.Size - 1] && h[2, 2] && !h[1, 1]);
            // the codes below were read back by an independent decoder (OpenCV) when this was written; their modules must not change
            t.Equal("與當初實際解碼確認的圖案相同（短網址，第 3 版）", "c958f522", Fingerprint(h));
            t.Equal("與當初實際解碼確認的圖案相同（UTF-8，第 1 版）", "445c88df", Fingerprint(QrCode.Encode("手機 ✦")));
            t.Equal("與當初實際解碼確認的圖案相同（300 位元組 H，第 18 版）", "8be263a9", Fingerprint(QrCode.Encode(Repeat("SentriPet 3.0 ", 300), QrCode.Ecc.High)));

            string dump = Environment.GetEnvironmentVariable("SENTRIPET_QR_DUMP");
            if (!string.IsNullOrEmpty(dump))
            {
                Directory.CreateDirectory(dump);
                var manifest = new List<object>();
                var samples = new List<KeyValuePair<string, QrCode.Ecc>>
                {
                    new KeyValuePair<string, QrCode.Ecc>("https://github.com/daven55663/SentriPet-AI", QrCode.Ecc.Medium),
                    new KeyValuePair<string, QrCode.Ecc>("手機 ✦", QrCode.Ecc.Medium),
                    new KeyValuePair<string, QrCode.Ecc>(Repeat("SentriPet 3.0 ", 300), QrCode.Ecc.High),
                    new KeyValuePair<string, QrCode.Ecc>(PhonePairing.Link(FixedSecret, "Desk PC 書房", new List<string> { "192.168.1.20:47292", "10.0.0.7:47292" }), QrCode.Ecc.Medium),
                };
                var rnd = new Random(7);
                foreach (int len in new[] { 1, 14, 15, 30, 61, 100, 150, 230, 320, 500, 700, 1000, 1400 })
                    foreach (var ecc in new[] { QrCode.Ecc.Low, QrCode.Ecc.Medium, QrCode.Ecc.Quartile, QrCode.Ecc.High })
                    {
                        var chars = new char[len];
                        for (int i = 0; i < len; i++) chars[i] = (char)rnd.Next(33, 127);
                        samples.Add(new KeyValuePair<string, QrCode.Ecc>(new string(chars), ecc));
                    }
                for (int i = 0; i < samples.Count; i++)
                {
                    QrCode c;
                    try { c = QrCode.Encode(samples[i].Key, samples[i].Value); } catch (ArgumentException) { continue; }
                    string name = "qr" + i.ToString("000") + ".pbm";
                    File.WriteAllText(Path.Combine(dump, name), c.ToPbm(4));
                    manifest.Add(new Dictionary<string, object> { { "file", name }, { "text", samples[i].Key }, { "version", c.Version }, { "ecc", samples[i].Value.ToString() }, { "mask", c.Mask }, { "fingerprint", Fingerprint(c) } });
                }
                File.WriteAllText(Path.Combine(dump, "manifest.json"), Json.Serialize(manifest, true), new UTF8Encoding(false));
            }
        }

        static string Repeat(string s, int length)
        {
            var sb = new StringBuilder();
            while (sb.Length < length) sb.Append(s);
            return sb.ToString(0, length);
        }

        /// <summary>The first 8 hex digits of SHA-256 over the modules, row by row.</summary>
        internal static string Fingerprint(QrCode q)
        {
            var sb = new StringBuilder();
            for (int y = 0; y < q.Size; y++)
                for (int x = 0; x < q.Size; x++) sb.Append(q[x, y] ? '1' : '0');
            return Convert.ToHexString(SHA256.HashData(Encoding.ASCII.GetBytes(sb.ToString()))).Substring(0, 8).ToLowerInvariant();
        }

        // ------------------------------------------------------------------ LAN server

        static void Routes(TestKit t)
        {
            byte[] envelope = null;
            string token = "tok";
            var s = new PhoneServer(() => envelope, () => token, System.Net.IPAddress.Loopback);
            int status = 0;
            string type = null;
            Func<string, byte[]> get = head => s.Respond(head, out status, out type);
            get("GET /sentripet/v1/snapshot HTTP/1.1\r\nHost: 192.168.1.20:47292");
            t.Equal("沒有權杖：401", 401, status);
            get("GET /sentripet/v1/snapshot HTTP/1.1\r\nAuthorization: Bearer nope");
            t.Equal("權杖不對：401", 401, status);
            get("GET /sentripet/v1/snapshot HTTP/1.1\r\nAuthorization: Basic tok");
            t.Equal("不是 Bearer：401", 401, status);
            get("GET /sentripet/v1/snapshot HTTP/1.1\r\nauthorization: bearer tok");
            t.Equal("權杖對了但還沒有資料：503", 503, status);
            envelope = new byte[] { 1, 2, 3 };
            var body = get("GET /sentripet/v1/snapshot?t=1 HTTP/1.1\r\nAuthorization: Bearer tok");
            t.Check("權杖對：200 + 密文", status == 200 && type == "application/octet-stream" && body.SequenceEqual(envelope) && s.Served == 1);
            get("GET /usage.json HTTP/1.1\r\nAuthorization: Bearer tok");
            t.Equal("OBS 的路徑在這裡不存在：404", 404, status);
            get("POST /sentripet/v1/snapshot HTTP/1.1\r\nAuthorization: Bearer tok");
            t.Equal("只收 GET：405", 405, status);
            token = null;
            get("GET /sentripet/v1/snapshot HTTP/1.1\r\nAuthorization: Bearer ");
            t.Equal("還沒配對：一律 401", 401, status);
            get("garbage");
            t.Equal("看不懂的請求：400", 400, status);
        }

        static void Socket(TestKit t)
        {
            string file = Path.Combine(t.TempDir("phone-sync"), "phone.json");
            var sync = new PhoneSync(file, System.Net.IPAddress.Loopback);
            try
            {
                sync.Apply(true, true, 0, Now);
                t.Check("打開手機同步：第一次自動產生配對金鑰，區網服務開始", sync.Pairing.Paired && File.Exists(file) && sync.ServerRunning && sync.ServerPort > 0);
                var lan = new List<string> { "127.0.0.1:" + sync.ServerPort };
                sync.Update(Views(58.26), Events(), lan, Now);
                t.Equal("第一次：加密一次", 1, sync.Seals);
                sync.Update(Views(58.26), Events(), lan, Now.AddSeconds(20));
                t.Equal("數字沒變：不重新加密", 1, sync.Seals);
                sync.Update(Views(57), Events(), lan, Now.AddSeconds(21));
                t.Equal("數字變了：馬上重新加密", 2, sync.Seals);
                sync.Update(Views(57), Events(), lan, Now.AddSeconds(21 + 61));
                t.Equal("沒變也每分鐘一次（手機看得出電腦還開著）", 3, sync.Seals);

                string token = PhoneCrypto.Token(sync.Pairing.Secret);
                var reply = Ask(sync.ServerPort, "GET " + PhoneServer.SnapshotPath + " HTTP/1.1\r\nHost: 127.0.0.1\r\nAuthorization: Bearer " + token + "\r\n\r\n");
                int split = IndexOf(reply, Encoding.ASCII.GetBytes("\r\n\r\n"));
                string head = split > 0 ? Encoding.ASCII.GetString(reply, 0, split) : "";
                t.Check("真的連線：200、不讓快取", head.StartsWith("HTTP/1.1 200") && head.Contains("Cache-Control: no-store"), head.Split('\r')[0]);
                var body = split > 0 ? reply.Skip(split + 4).ToArray() : new byte[0];
                var plain = PhoneCrypto.Open(PhoneCrypto.Key(sync.Pairing.Secret), body);
                var o = plain != null ? Json.Obj(Json.Parse(Encoding.UTF8.GetString(plain))) : null;
                t.Check("手機用配對金鑰解開，是最新的快照", o != null && Json.Str(Json.Get(o, "format")) == "sentripet-phone" &&
                                                     Json.Num(Json.Get(Json.Obj(Json.Arr(Json.Get(o, "providers"))[0]), "remaining")) == 57 &&
                                                     Json.Str(Json.Get(o, "updatedAt")) == "2026-12-02T08:01:22Z");
                t.Check("連線內容看不到用量（只有密文）", !Encoding.UTF8.GetString(reply).Contains("Claude"));

                sync.Renew(Now.AddMinutes(5));
                reply = Ask(sync.ServerPort, "GET " + PhoneServer.SnapshotPath + " HTTP/1.1\r\nAuthorization: Bearer " + token + "\r\n\r\n");
                t.Check("換新金鑰：之前配對的手機拿不到（401）", Encoding.ASCII.GetString(reply).StartsWith("HTTP/1.1 401"));
                sync.Apply(true, false, 0, Now);
                t.Check("關掉區網：服務停止，配對金鑰保留", !sync.ServerRunning && sync.Pairing.Paired);
                sync.Apply(false, true, 0, Now);
                sync.Update(Views(57), Events(), lan, Now.AddMinutes(10));
                t.Check("關掉手機同步：不再加密、不開服務", !sync.ServerRunning && sync.Sealed == null);
            }
            finally { sync.Dispose(); }
        }

        static int IndexOf(byte[] hay, byte[] needle)
        {
            for (int i = 0; i + needle.Length <= hay.Length; i++)
            {
                int j = 0;
                while (j < needle.Length && hay[i + j] == needle[j]) j++;
                if (j == needle.Length) return i;
            }
            return -1;
        }

        static byte[] Ask(int port, string request)
        {
            using (var c = new TcpClient())
            {
                c.ReceiveTimeout = 5000;
                c.Connect(System.Net.IPAddress.Loopback, port);
                var st = c.GetStream();
                var b = Encoding.ASCII.GetBytes(request);
                st.Write(b, 0, b.Length);
                var ms = new MemoryStream();
                st.CopyTo(ms);
                return ms.ToArray();
            }
        }
    }
}
