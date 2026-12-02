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
        public PhoneServer(Func<byte[]> envelope, Func<string> token, IPAddress bind = null)
        {
            this.envelope = envelope;
            this.token = token;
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
            return e;
        }

        static byte[] Text(string s) { return Encoding.UTF8.GetBytes(s + "\n"); }
    }

    /// <summary>
    /// Phone sync on the computer (#48): the pairing, the sealed snapshot (renewed when the numbers change, or once a
    /// minute so the phone can tell the computer still runs) and the LAN server — everything but the settings page.
    /// </summary>
    class PhoneSync : IDisposable
    {
        public static readonly TimeSpan Heartbeat = TimeSpan.FromMinutes(1);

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

        public PhoneSync(string file, IPAddress bind = null)
        {
            Pairing = new PhonePairing(file).Load();
            this.bind = bind;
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
                if (server == null) server = new PhoneServer(() => sealedSnapshot, () => token, bind);
                if (!server.Running || server.Port != port) server.Start(port);
            }
            else if (server != null) server.Stop();
            if (!on) { sealedSnapshot = null; lastContent = null; }
        }

        /// <summary>Unpair every phone: a new secret.</summary>
        public void Renew(DateTime nowUtc)
        {
            Pairing.Renew(nowUtc);
            Keys();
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

        /// <summary>New numbers: seal them again when something changed, or a minute passed.</summary>
        public void Update(IList<ProviderView> views, IList<AgentEvent> events, IList<string> addresses, DateTime nowUtc)
        {
            if (!On || key == null) return;
            var o = PhoneSnapshot.Build(views, events, addresses, nowUtc);
            string withTime = Json.Serialize(o, false);
            o.Remove("updatedAt");
            string content = Json.Serialize(o, false);
            if (content == lastContent && nowUtc - lastSeal < Heartbeat) return;
            sealedSnapshot = PhoneCrypto.Seal(key, Encoding.UTF8.GetBytes(withTime));
            lastContent = content;
            lastSeal = nowUtc;
            Seals++;
        }

        public void Dispose() { if (server != null) server.Stop(); }
    }
}
