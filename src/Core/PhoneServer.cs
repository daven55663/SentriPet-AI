using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace SentriPet
{
    /// <summary>
    /// The phone's way in on the same Wi-Fi (3.0, #48). Only while the user has turned on phone sync and "directly on
    /// the same Wi-Fi"; a separate server from the OBS page (UsageServer stays on 127.0.0.1):
    ///   GET /sentripet/v1/snapshot   with "Authorization: Bearer &lt;token&gt;" (derived from the pairing secret)
    ///                                answers the sealed usage snapshot (application/octet-stream, see PhoneCrypto)
    /// Everything else is 404, a missing or wrong token 401. The body is encrypted, so someone else on the network
    /// learns nothing from it even if they saw it; the token keeps them from even getting the ciphertext.
    /// </summary>
    class PhoneServer : IDisposable
    {
        public const int DefaultPort = 47292;
        public const string SnapshotPath = "/sentripet/v1/snapshot";
        const int MaxClients = 8;

        readonly Func<byte[]> envelope;
        readonly Func<string> token;
        readonly Action served;
        readonly IPAddress bind;
        readonly SemaphoreSlim clients = new SemaphoreSlim(MaxClients);
        TcpListener listener;
        CancellationTokenSource stop;

        public int Port { get; private set; }
        public bool Running { get { return listener != null; } }
        /// <summary>How many snapshots were handed out (tests, the settings page).</summary>
        public int Served;
        public DateTime? LastServedUtc;

        /// <param name="envelope">the sealed snapshot right now (null while starting)</param>
        /// <param name="token">the token a phone has to show</param>
        /// <param name="bind">IPAddress.Any for the LAN; the tests use the loopback address</param>
        /// <param name="served">called after a phone got the snapshot (it was on the same Wi-Fi: the remote pass runs on)</param>
        public PhoneServer(Func<byte[]> envelope, Func<string> token, IPAddress bind = null, Action served = null)
        {
            this.envelope = envelope;
            this.token = token;
            this.served = served;
            this.bind = bind ?? IPAddress.Any;
        }

        public bool Start(int port)
        {
            Stop();
            try
            {
                var l = new TcpListener(bind, port);
                l.Start();
                listener = l;
                Port = ((IPEndPoint)l.LocalEndpoint).Port;
                stop = new CancellationTokenSource();
                var t = stop.Token;
                Task.Run(() => AcceptLoop(l, t));
                Log.Info("phone server on " + bind + ":" + Port);
                return true;
            }
            catch (Exception ex)
            {
                Log.Warn("phone server: port " + port + ": " + ex.Message);
                listener = null;
                return false;
            }
        }

        public void Stop()
        {
            if (listener == null) return;
            try { stop.Cancel(); } catch { }
            try { listener.Stop(); } catch { }
            listener = null;
        }

        public void Dispose() { Stop(); }

        async Task AcceptLoop(TcpListener l, CancellationToken t)
        {
            while (!t.IsCancellationRequested)
            {
                TcpClient client;
                try { client = await l.AcceptTcpClientAsync(t).ConfigureAwait(false); }
                catch { return; }
                if (!clients.Wait(0)) { client.Dispose(); continue; }   // too many at once: drop
                _ = Task.Run(() => { try { Serve(client); } finally { clients.Release(); } });
            }
        }

        void Serve(TcpClient client)
        {
            using (client)
            {
                try
                {
                    client.ReceiveTimeout = 3000;
                    client.SendTimeout = 5000;
                    var stream = client.GetStream();
                    string head = UsageServer.ReadHead(stream);
                    if (head == null) return;
                    int status;
                    string contentType;
                    byte[] body = Respond(head, out status, out contentType);
                    var sb = new StringBuilder();
                    sb.Append("HTTP/1.1 ").Append(status).Append(' ').Append(UsageServer.Reason(status)).Append("\r\n");
                    sb.Append("Content-Type: ").Append(contentType).Append("\r\n");
                    sb.Append("Content-Length: ").Append(body.Length).Append("\r\n");
                    sb.Append("Cache-Control: no-store\r\n");
                    sb.Append("Connection: close\r\n\r\n");
                    var h = Encoding.ASCII.GetBytes(sb.ToString());
                    stream.Write(h, 0, h.Length);
                    if (!head.StartsWith("HEAD ", StringComparison.Ordinal)) stream.Write(body, 0, body.Length);
                    stream.Flush();
                }
                catch (Exception ex) when (ex is IOException || ex is SocketException || ex is ObjectDisposedException) { }
                catch (Exception ex) { Log.Warn("phone server: " + ex.Message); }
            }
        }

        /// <summary>The answer to one request (separate from the socket, for the tests).</summary>
        internal byte[] Respond(string head, out int status, out string contentType)
        {
            contentType = "text/plain; charset=utf-8";
            var lines = head.Split(new[] { "\r\n" }, StringSplitOptions.None);
            var parts = lines[0].Split(' ');
            if (parts.Length < 3) { status = 400; return Text("bad request"); }
            string method = parts[0], path = parts[1];
            int q = path.IndexOfAny(new[] { '?', '#' });
            if (q >= 0) path = path.Substring(0, q);
            if (path != SnapshotPath) { status = 404; return Text("not found"); }
            if (method != "GET" && method != "HEAD") { status = 405; return Text("only GET"); }
            string auth = null;
            for (int i = 1; i < lines.Length; i++)
            {
                int c = lines[i].IndexOf(':');
                if (c > 0 && lines[i].Substring(0, c).Trim().Equals("Authorization", StringComparison.OrdinalIgnoreCase))
                    auth = lines[i].Substring(c + 1).Trim();
            }
            string expected = token();
            if (expected == null || auth == null || !auth.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase) ||
                !PhoneCrypto.SameToken(auth.Substring(7).Trim(), expected))
            {
                status = 401;
                return Text("pair this phone again");
            }
            var e = envelope();
            if (e == null) { status = 503; return Text("starting"); }
            status = 200;
            contentType = "application/octet-stream";
            Interlocked.Increment(ref Served);
            LastServedUtc = DateTime.UtcNow;
            if (served != null) served();
            return e;
        }

        static byte[] Text(string s) { return Encoding.UTF8.GetBytes(s + "\n"); }
    }

    /// <summary>
    /// Phone sync on the computer (#48): the pairing, the sealed snapshot (renewed when the numbers change, or once a
    /// minute so the phone can tell the computer still runs) and the LAN server — everything but the settings page.
    /// "Away from home" (#51): the remote pass rides in the LAN snapshot; while it is valid (14 days from the last time a
    /// phone got it on the same Wi-Fi) a copy without it and without the LAN addresses goes to the relay, and done /
    /// waiting moments go out as notifications.
    /// </summary>
    class PhoneSync : IDisposable
    {
        public static readonly TimeSpan Heartbeat = TimeSpan.FromMinutes(1);
        /// <summary>The relay's copy: at most once a minute when something changed, at least every ten minutes.</summary>
        public static readonly TimeSpan RelayMinInterval = TimeSpan.FromMinutes(1), RelayHeartbeat = TimeSpan.FromMinutes(10);

        public enum RemoteState { Off, NoRelay, WaitingForPhone, Active, Expired }

        public readonly PhonePairing Pairing;
        readonly IPAddress bind;
        PhoneServer server;
        byte[] key;
        string token;
        volatile byte[] sealedSnapshot;
        string lastContent;
        DateTime lastSeal = DateTime.MinValue;
        List<string> lan = new List<string>();
        DateTime lanAt = DateTime.MinValue;

        // away from home (#51)
        readonly object remoteGate = new object();
        readonly Func<string, RelayClient> newRelay;
        RelayClient relay, previousRelay;
        RemotePass remote;
        bool remoteWanted;
        string lastRelayContent;
        DateTime lastRelayQueued = DateTime.MinValue;
        bool expiredDeleted;

        /// <param name="newRelay">makes the relay client for an address (the tests hand in a stand-in)</param>
        public PhoneSync(string file, IPAddress bind = null, Func<string, RelayClient> newRelay = null)
        {
            Pairing = new PhonePairing(file).Load();
            this.bind = bind;
            this.newRelay = newRelay ?? (url => new RelayClient(url));
            Keys();
        }

        public bool On { get; private set; }
        public bool ServerRunning { get { return server != null && server.Running; } }
        public int ServerPort { get { return server != null ? server.Port : 0; } }
        public int Served { get { return server != null ? server.Served : 0; } }
        public DateTime? LastServedUtc { get { return server != null ? server.LastServedUtc : null; } }
        /// <summary>The sealed snapshot handed out right now (null before the first Update).</summary>
        public byte[] Sealed { get { return sealedSnapshot; } }
        /// <summary>How many times the snapshot was sealed (tests).</summary>
        public int Seals { get; private set; }

        void Keys()
        {
            key = Pairing.Paired ? PhoneCrypto.Key(Pairing.Secret) : null;
            token = Pairing.Paired ? PhoneCrypto.Token(Pairing.Secret) : null;
            lock (remoteGate)
            {
                remote = Pairing.RemotePass != null ? new RemotePass(Pairing.RemotePass) : null;
                lastRelayContent = null;
                lastRelayQueued = DateTime.MinValue;
                expiredDeleted = false;
            }
            sealedSnapshot = null;
            lastContent = null;
        }

        /// <summary>The switches changed (or the app started): pair the first time, start or stop the LAN server.</summary>
        public void Apply(bool on, bool lanOn, int port, DateTime nowUtc)
        {
            On = on;
            if (on && !Pairing.Paired) { Pairing.Renew(nowUtc); Keys(); }
            if (on && lanOn)
            {
                if (server == null) server = new PhoneServer(() => sealedSnapshot, () => token, bind, ServedOnLan);
                if (!server.Running || server.Port != port) server.Start(port);
            }
            else if (server != null) server.Stop();
            if (!on) { sealedSnapshot = null; lastContent = null; ApplyRemote(false, null); }
        }

        /// <summary>"Away from home" on or off, and the relay's address (null or not https: no relay to use).</summary>
        public void ApplyRemote(bool wanted, string relayUrl)
        {
            string url = RelayClient.Normalize(relayUrl);
            bool use = On && wanted && url != null && Pairing.Paired;
            lock (remoteGate)
            {
                remoteWanted = On && wanted;
                if (use && (relay == null || relay.BaseUrl != url))
                {
                    // another relay: delete the pass on the old one; phones learn the new address on the same Wi-Fi
                    if (relay != null && remote != null) { relay.Delete(remote); Pairing.NewRemote(); }
                    if (previousRelay != null) previousRelay.Dispose();
                    previousRelay = relay;
                    relay = newRelay(url);
                }
                if (use && Pairing.RemotePass == null) Pairing.NewRemote();
                if (!use && Pairing.RemotePass != null)
                {
                    if (relay != null && remote != null) relay.Delete(remote);
                    Pairing.ForgetRemote();
                }
            }
            Keys();
        }

        /// <summary>Unpair every phone: a new secret (and a new remote pass; the old one is deleted on the relay).</summary>
        public void Renew(DateTime nowUtc)
        {
            lock (remoteGate) if (relay != null && remote != null) relay.Delete(remote);
            Pairing.Renew(nowUtc);
            Keys();
        }

        /// <summary>A phone got the snapshot on the same Wi-Fi (from the LAN server's threads).</summary>
        void ServedOnLan()
        {
            lock (remoteGate)
            {
                if (remote == null || relay == null) return;
                bool wasValid = Valid(DateTime.UtcNow);
                Pairing.SeenOnLan(DateTime.UtcNow);
                if (!wasValid) { lastRelayQueued = DateTime.MinValue; expiredDeleted = false; }
            }
        }

        /// <summary>Tests: a phone got the snapshot on the same Wi-Fi at this time.</summary>
        internal void ServedAt(DateTime nowUtc)
        {
            lock (remoteGate)
            {
                if (remote == null || relay == null) return;
                bool wasValid = Valid(nowUtc);
                Pairing.SeenOnLan(nowUtc);
                if (!wasValid) { lastRelayQueued = DateTime.MinValue; expiredDeleted = false; }
            }
        }

        bool Valid(DateTime nowUtc) { return Pairing.LanSeenAt.HasValue && nowUtc < Pairing.LanSeenAt.Value.AddDays(RemotePass.Days); }

        /// <summary>Where "away from home" stands (the settings page).</summary>
        public RemoteState Remote(DateTime nowUtc)
        {
            lock (remoteGate)
            {
                if (!remoteWanted) return RemoteState.Off;
                if (relay == null || remote == null) return RemoteState.NoRelay;
                if (!Pairing.LanSeenAt.HasValue) return RemoteState.WaitingForPhone;
                return Valid(nowUtc) ? RemoteState.Active : RemoteState.Expired;
            }
        }

        /// <summary>When the remote pass runs out (14 days after a phone last got it on the same Wi-Fi).</summary>
        public DateTime? RemoteExpiresUtc
        {
            get { lock (remoteGate) return remote != null && Pairing.LanSeenAt.HasValue ? Pairing.LanSeenAt.Value.AddDays(RemotePass.Days) : (DateTime?)null; }
        }

        /// <summary>The relay client in use (the settings page shows its last upload; the tests wait for it).</summary>
        public RelayClient Relay { get { lock (remoteGate) return relay; } }

        /// <summary>The relay's channel of the current pass (tests).</summary>
        public string RemoteChannel { get { lock (remoteGate) return remote != null ? remote.Channel : null; } }

        /// <summary>Claude Code or Codex finished or waits: a sealed notification through the relay, while the pass is valid.</summary>
        public void Notify(AgentEvent e, string name, DateTime nowUtc)
        {
            if (!On || e == null) return;
            lock (remoteGate)
            {
                if (remote == null || relay == null || !Valid(nowUtc)) return;
                var o = new Dictionary<string, object>
                {
                    { "provider", e.Source }, { "name", name ?? e.Source }, { "kind", e.Kind },
                    { "at", e.At.ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", System.Globalization.CultureInfo.InvariantCulture) },
                    { "seconds", e.Seconds >= 0 ? (object)Math.Round(e.Seconds) : null },
                };
                relay.Notify(remote, PhoneCrypto.Seal(remote.Key, Encoding.UTF8.GetBytes(Json.Serialize(o, false))), e.Kind);
            }
        }

        /// <summary>This computer's LAN addresses with the server's port (looked up at most once a minute).</summary>
        public List<string> Addresses(int port, DateTime nowUtc)
        {
            if (nowUtc - lanAt > TimeSpan.FromMinutes(1) || (lan.Count > 0 && !lan[0].EndsWith(":" + port, StringComparison.Ordinal)))
            {
                lan = Lan.Addresses(port);
                lanAt = nowUtc;
            }
            return lan;
        }

        /// <summary>The QR code's text right now.</summary>
        public string Link(string name, IList<string> addresses)
        {
            return Pairing.Paired ? PhonePairing.Link(Pairing.Secret, name, addresses) : null;
        }

        /// <summary>New numbers: seal them again when something changed, or a minute passed; the relay's copy likewise
        /// (at most once a minute, at least every ten) while the remote pass is valid.</summary>
        public void Update(IList<ProviderView> views, IList<AgentEvent> events, IList<string> addresses, DateTime nowUtc)
        {
            if (!On || key == null) return;
            var o = PhoneSnapshot.Build(views, events, addresses, nowUtc);
            UpdateRelay(o, nowUtc);
            lock (remoteGate)
                if (remote != null && relay != null)
                    o["remote"] = new Dictionary<string, object> { { "pass", PhoneCrypto.B64Url(remote.Pass) }, { "relay", relay.BaseUrl }, { "days", RemotePass.Days } };
            string withTime = Json.Serialize(o, false);
            o.Remove("updatedAt");
            string content = Json.Serialize(o, false);
            if (content == lastContent && nowUtc - lastSeal < Heartbeat) return;
            sealedSnapshot = PhoneCrypto.Seal(key, Encoding.UTF8.GetBytes(withTime));
            lastContent = content;
            lastSeal = nowUtc;
            Seals++;
        }

        /// <summary>The relay's copy: the snapshot without the LAN addresses (and never with the pass).</summary>
        void UpdateRelay(Dictionary<string, object> snapshot, DateTime nowUtc)
        {
            lock (remoteGate)
            {
                if (remote == null || relay == null) return;
                if (!Valid(nowUtc))
                {
                    // expired (or never fetched on the same Wi-Fi): nothing goes out; once expired, delete it there too
                    if (Pairing.LanSeenAt.HasValue && !expiredDeleted) { relay.Delete(remote); expiredDeleted = true; }
                    return;
                }
                var copy = new Dictionary<string, object>(snapshot);
                copy.Remove("lan");
                string withTime = Json.Serialize(copy, false);
                copy.Remove("updatedAt");
                string content = Json.Serialize(copy, false);
                var since = nowUtc - lastRelayQueued;
                if ((content != lastRelayContent && since >= RelayMinInterval) || since >= RelayHeartbeat)
                {
                    relay.Snapshot(remote, PhoneCrypto.Seal(remote.Key, Encoding.UTF8.GetBytes(withTime)), Pairing.LanSeenAt.Value.AddDays(RemotePass.Days));
                    lastRelayContent = content;
                    lastRelayQueued = nowUtc;
                }
                else relay.Kick();
            }
        }

        public void Dispose()
        {
            if (server != null) server.Stop();
            lock (remoteGate)
            {
                if (relay != null) relay.Dispose();
                if (previousRelay != null) previousRelay.Dispose();
            }
        }
    }
}
