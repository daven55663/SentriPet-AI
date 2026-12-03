using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace SentriPet
{
    /// <summary>"Away from home" (3.0 phase 4, #51): the remote pass, its 14 days, the relay's copy and the notifications.</summary>
    static class PhoneRemoteTests
    {
        public static void Run(TestKit t)
        {
            t.Section("在外面也能看（#51）：遠端通行證、14 天的期限、中繼、推播");
            t.Run("Relay address", () => Address(t));
            t.Run("Remote pass", () => Pass(t));
            t.Run("Relay client", () => Client(t));
        }

        static readonly DateTime Now = new DateTime(2026, 12, 2, 8, 0, 0, DateTimeKind.Utc);

        /// <summary>A stand-in relay: records every request and answers with the status set for it.</summary>
        internal sealed class FakeRelay : HttpMessageHandler
        {
            public sealed class Call
            {
                public string Method, Path, Auth;
                public Dictionary<string, string> Headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                public byte[] Body;
            }

            public readonly List<Call> Calls = new List<Call>();
            public int Status = 204;
            public string RetryAfter;
            /// <summary>When set, every answer waits for it (the client stays busy while a test queues more).</summary>
            public ManualResetEventSlim Hold;

            public int Count { get { lock (Calls) return Calls.Count; } }

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancel)
            {
                var c = new Call { Method = request.Method.Method, Path = request.RequestUri.AbsolutePath };
                if (request.Headers.Authorization != null) c.Auth = request.Headers.Authorization.Scheme + " " + request.Headers.Authorization.Parameter;
                foreach (var h in request.Headers) c.Headers[h.Key] = string.Join(",", h.Value);
                if (request.Content != null) c.Body = await request.Content.ReadAsByteArrayAsync(cancel).ConfigureAwait(false);
                lock (Calls) Calls.Add(c);
                if (Hold != null) await Task.Run(() => Hold.Wait(TimeSpan.FromSeconds(5)), cancel).ConfigureAwait(false);
                var r = new HttpResponseMessage((HttpStatusCode)Status);
                if (RetryAfter != null) r.Headers.Add("Retry-After", RetryAfter);
                return r;
            }

            public List<Call> Take()
            {
                lock (Calls) { var list = Calls.ToList(); Calls.Clear(); return list; }
            }
        }

        static void Address(TestKit t)
        {
            t.Equal("https 的位址：去掉結尾的斜線", "https://relay.example.com", RelayClient.Normalize(" https://relay.example.com/ "));
            t.Equal("可以有路徑", "https://example.com/sentripet", RelayClient.Normalize("https://example.com/sentripet/"));
            t.Equal("本機的 http（自己在電腦上跑中繼）可以", "http://127.0.0.1:8787", RelayClient.Normalize("http://127.0.0.1:8787"));
            t.Check("其他的 http、ftp、帶帳密或查詢字串、空的：不用", RelayClient.Normalize("http://relay.example.com") == null && RelayClient.Normalize("ftp://x") == null
                && RelayClient.Normalize("https://user:pw@relay.example.com") == null && RelayClient.Normalize("https://relay.example.com/?a=1") == null
                && RelayClient.Normalize("") == null && RelayClient.Normalize(null) == null && RelayClient.Normalize("not a url") == null);
        }

        static Dictionary<string, object> Open(byte[] key, byte[] envelope)
        {
            var plain = PhoneCrypto.Open(key, envelope);
            return plain == null ? null : Json.Obj(Json.Parse(Encoding.UTF8.GetString(plain)));
        }

        static void Pass(TestKit t)
        {
            string file = Path.Combine(t.TempDir("phone-remote"), "phone.json");
            var relay = new FakeRelay();
            var made = new List<RelayClient>();
            Func<string, RelayClient> factory = url => { var c = new RelayClient(url, relay); made.Add(c); return c; };
            using (var sync = new PhoneSync(file, IPAddress.Loopback, factory))
            {
                var views = PhoneTests.Views(58.26);
                var lan = new List<string> { "192.168.1.20:47292" };
                sync.Apply(true, false, 0, Now);
                t.Equal("關閉時：在外面也能看＝關", PhoneSync.RemoteState.Off, sync.Remote(Now));

                // no relay to use (SentriPet's is not open yet, or an address that is not https)
                sync.ApplyRemote(true, "http://relay.example.com");
                t.Equal("沒有可用的中繼：顯示「還沒開放」，不產生通行證", PhoneSync.RemoteState.NoRelay, sync.Remote(Now));
                t.Check("沒有中繼時沒有通行證", sync.Pairing.RemotePass == null);

                sync.ApplyRemote(true, "https://relay.example.com");
                t.Equal("打開後：等手機在同一個 Wi-Fi 拿一次", PhoneSync.RemoteState.WaitingForPhone, sync.Remote(Now));
                t.Check("通行證：32 位元組，和配對金鑰不同", sync.Pairing.RemotePass != null && sync.Pairing.RemotePass.Length == 32 && !sync.Pairing.RemotePass.SequenceEqual(sync.Pairing.Secret));
                var pass = new RemotePass(sync.Pairing.RemotePass);

                sync.Update(views, null, lan, Now);
                var lanSnap = Open(PhoneCrypto.Key(sync.Pairing.Secret), sync.Sealed);
                var remote = lanSnap != null ? Json.Obj(Json.Get(lanSnap, "remote")) : null;
                t.Check("同一個 Wi-Fi 的快照帶著通行證、中繼位址與 14 天", remote != null && Json.Str(Json.Get(remote, "pass")) == PhoneCrypto.B64Url(pass.Pass)
                    && Json.Str(Json.Get(remote, "relay")) == "https://relay.example.com" && Json.Num(Json.Get(remote, "days")) == 14);
                made[0].WaitIdle(2000);
                t.Equal("手機還沒拿到通行證：什麼都不上傳", 0, relay.Take().Count);

                // a phone got it on the same Wi-Fi: 14 days from now
                sync.ServedAt(Now);
                t.Equal("手機在同一個 Wi-Fi 拿到之後：有效", PhoneSync.RemoteState.Active, sync.Remote(Now));
                t.Equal("有效期限＝最後一次在同一個 Wi-Fi 拿到後 14 天", Now.AddDays(14), sync.RemoteExpiresUtc);
                sync.Update(views, null, lan, Now);
                made[0].WaitIdle(3000);
                var calls = relay.Take();
                var put = calls.FirstOrDefault(c => c.Method == "PUT");
                t.Check("上傳到中繼：PUT /v1/c/<頻道>/snapshot", put != null && put.Path == "/v1/c/" + pass.Channel + "/snapshot", put != null ? put.Path : "no PUT");
                t.Check("帶著寫入權杖、讀取權杖的雜湊與到期時間", put != null && put.Auth == "Bearer " + pass.Write && put.Headers["X-SentriPet-Read"] == PhoneCrypto.TokenHash(pass.Read)
                    && put.Headers["X-SentriPet-Expires"] == ((long)(Now.AddDays(14) - DateTime.UnixEpoch).TotalSeconds).ToString());
                var relaySnap = put != null ? Open(pass.Key, put.Body) : null;
                t.Check("中繼的那份以中繼金鑰加密，沒有通行證與區網位址", relaySnap != null && !relaySnap.ContainsKey("remote") && !relaySnap.ContainsKey("lan")
                    && Json.Arr(Json.Get(relaySnap, "providers")).Count == 2);
                t.Check("配對金鑰解不開中繼的那份", put != null && PhoneCrypto.Open(PhoneCrypto.Key(sync.Pairing.Secret), put.Body) == null);

                // how often: at most once a minute when something changed, at least every ten minutes
                sync.Update(PhoneTests.Views(40), null, lan, Now.AddSeconds(30));
                made[0].WaitIdle(2000);
                t.Equal("數字變了但不到一分鐘：先不上傳", 0, relay.Take().Count(c => c.Method == "PUT"));
                sync.Update(PhoneTests.Views(40), null, lan, Now.AddSeconds(70));
                made[0].WaitIdle(2000);
                t.Equal("過了一分鐘：上傳新的數字", 1, relay.Take().Count(c => c.Method == "PUT"));
                sync.Update(PhoneTests.Views(40), null, lan, Now.AddMinutes(5));
                made[0].WaitIdle(2000);
                t.Equal("數字沒變：不上傳", 0, relay.Take().Count(c => c.Method == "PUT"));
                sync.Update(PhoneTests.Views(40), null, lan, Now.AddMinutes(12));
                made[0].WaitIdle(2000);
                t.Equal("數字沒變也每十分鐘上傳一次（手機看得出電腦還開著）", 1, relay.Take().Count(c => c.Method == "PUT"));

                // notifications
                var done = new AgentEvent { Source = "claude", Kind = AgentEvent.Done, At = Now.AddMinutes(12), Seconds = 61.4, Project = "my-secret-project" };
                sync.Notify(done, "Claude", Now.AddMinutes(12));
                made[0].WaitIdle(2000);
                var post = relay.Take().FirstOrDefault(c => c.Method == "POST");
                var note = post != null ? Open(pass.Key, post.Body) : null;
                t.Check("推播：POST /notify，種類放在標頭", post != null && post.Path == "/v1/c/" + pass.Channel + "/notify" && post.Headers["X-SentriPet-Kind"] == "done" && post.Auth == "Bearer " + pass.Write);
                t.Check("推播內容加密：AI、名稱、種類、時間、秒數，沒有專案名稱", note != null && Json.Str(Json.Get(note, "provider")) == "claude" && Json.Str(Json.Get(note, "name")) == "Claude"
                    && Json.Str(Json.Get(note, "kind")) == "done" && Json.Str(Json.Get(note, "at")) == "2026-12-02T08:12:00Z" && Json.Num(Json.Get(note, "seconds")) == 61
                    && !Encoding.UTF8.GetString(PhoneCrypto.Open(pass.Key, post.Body)).Contains("secret"));

                // the phone stays away: 14 days later it stops, and the relay's copy is deleted
                var later = Now.AddDays(14).AddMinutes(1);
                t.Equal("14 天沒回到同一個 Wi-Fi：暫停", PhoneSync.RemoteState.Expired, sync.Remote(later));
                sync.Update(views, null, lan, later);
                made[0].WaitIdle(2000);
                var expired = relay.Take();
                t.Check("到期：刪除中繼上的資料，不再上傳", expired.Count == 1 && expired[0].Method == "DELETE" && expired[0].Path == "/v1/c/" + pass.Channel, string.Join(", ", expired.Select(c => c.Method + " " + c.Path)));
                sync.Notify(done, "Claude", later);
                sync.Update(views, null, lan, later.AddMinutes(20));
                made[0].WaitIdle(2000);
                t.Equal("到期之後：不推播、不上傳、也不再刪一次", 0, relay.Take().Count);

                // back on the same Wi-Fi: on again at once, with the same pass
                sync.ServedAt(later.AddHours(1));
                t.Equal("回到同一個 Wi-Fi：恢復", PhoneSync.RemoteState.Active, sync.Remote(later.AddHours(1)));
                sync.Update(views, null, lan, later.AddHours(1));
                made[0].WaitIdle(2000);
                t.Equal("恢復時立刻上傳", 1, relay.Take().Count(c => c.Method == "PUT"));

                // phone.json keeps the pass and when it was last renewed
                var reread = new PhonePairing(file).Load();
                t.Check("phone.json 記著通行證與最後一次在同一個 Wi-Fi 拿到的時間", reread.RemotePass != null && reread.RemotePass.SequenceEqual(pass.Pass) && reread.LanSeenAt == later.AddHours(1));
                t.Check("通行證不在 settings.json 那種地方：phone.json 裡沒有權杖或中繼金鑰", !File.ReadAllText(file).Contains(pass.Write) && !File.ReadAllText(file).Contains(pass.Read));

                // unpair every phone: the old channel goes, a new pass comes
                sync.Renew(later.AddHours(2));
                made[0].WaitIdle(2000);
                var renewed = relay.Take();
                t.Check("解除所有手機的配對：刪除舊的頻道", renewed.Any(c => c.Method == "DELETE" && c.Path == "/v1/c/" + pass.Channel));
                t.Check("換了新的通行證，要回到同一個 Wi-Fi 才有效", sync.RemoteChannel != null && sync.RemoteChannel != pass.Channel && sync.Remote(later.AddHours(2)) == PhoneSync.RemoteState.WaitingForPhone);

                // turned off: deleted there, forgotten here, and the LAN snapshot no longer carries a pass
                var second = new RemotePass(sync.Pairing.RemotePass);
                sync.ServedAt(later.AddHours(3));
                sync.ApplyRemote(false, "https://relay.example.com");
                made[0].WaitIdle(2000);
                t.Check("關掉在外面也能看：刪除中繼上的資料、忘掉通行證", relay.Take().Any(c => c.Method == "DELETE" && c.Path == "/v1/c/" + second.Channel) && sync.Pairing.RemotePass == null
                    && sync.Remote(later.AddHours(3)) == PhoneSync.RemoteState.Off);
                sync.Update(views, null, lan, later.AddHours(3));
                var after = Open(PhoneCrypto.Key(sync.Pairing.Secret), sync.Sealed);
                t.Check("關掉後同一個 Wi-Fi 的快照不再帶通行證", after != null && !after.ContainsKey("remote"));
            }
        }

        static void Client(TestKit t)
        {
            var relay = new FakeRelay { Status = 429, RetryAfter = "30" };
            var pass = new RemotePass(Enumerable.Range(0, 32).Select(i => (byte)(i * 7 + 3)).ToArray());
            using (var client = new RelayClient("https://relay.example.com", relay))
            {
                client.Snapshot(pass, new byte[] { 1, 2, 3 }, Now.AddDays(14));
                client.WaitIdle(2000);
                t.Check("太頻繁（429）：記下錯誤，先不再試", relay.Take().Count == 1 && client.Uploads == 0 && client.LastError == "HTTP 429");
                client.Snapshot(pass, new byte[] { 4, 5, 6 }, Now.AddDays(14));
                client.WaitIdle(500);
                t.Equal("中繼要求等待的期間不送出（新的快照留著等）", 0, relay.Take().Count);
            }
            var down = new FakeRelay { Status = 401 };
            using (var client = new RelayClient("https://relay.example.com", down))
            {
                client.Snapshot(pass, new byte[] { 1 }, Now.AddDays(14));
                client.WaitIdle(2000);
                client.Kick();
                client.WaitIdle(2000);
                t.Equal("權杖不對（401）：不會一直重送", 1, down.Take().Count);
            }
            var ok = new FakeRelay { Status = 204, Hold = new ManualResetEventSlim(false) };
            using (var client = new RelayClient("https://relay.example.com", ok))
            {
                // the client is busy with a first notification while the rest is queued, so what goes next does not
                // depend on how soon the thread pool starts the sending (a snapshot already on its way cannot be recalled)
                client.Notify(pass, new byte[] { 8 }, "done");
                var until = DateTime.UtcNow.AddSeconds(3);
                while (ok.Count == 0 && DateTime.UtcNow < until) Thread.Sleep(5);
                for (int i = 0; i < 3; i++) client.Snapshot(pass, new byte[] { (byte)i }, Now.AddDays(14));
                client.Notify(pass, new byte[] { 9 }, "waiting");
                client.Delete(pass);
                ok.Hold.Set();
                client.WaitIdle(3000);
                var calls = ok.Take();
                t.Check("刪除排在最前面，同一個頻道還在等的快照不送", calls.Count == 3 && calls[0].Method == "POST" && calls[1].Method == "DELETE" && calls.All(c => c.Method != "PUT"),
                    string.Join(", ", calls.Select(c => c.Method)));
                t.Check("推播照送", calls.Any(c => c.Method == "POST" && c.Headers["X-SentriPet-Kind"] == "waiting"));
            }
        }
    }
}
