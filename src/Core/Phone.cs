using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;

namespace SentriPet
{
    /// <summary>
    /// The phone's numbers (3.0, #48): the "usage snapshot" — a subset of usage.json version 1 without e-mail addresses,
    /// folder paths, chat titles or error texts — that SentriPet sends to a paired phone. Documented in docs/phone-sync.md;
    /// "version" goes up only when a field changes meaning or goes away.
    /// </summary>
    static class PhoneSnapshot
    {
        public const string Format = "sentripet-phone";
        public const int Version = 1;

        /// <summary>The snapshot for the providers shown right now, the recent done/waiting events and this computer's LAN addresses.</summary>
        public static Dictionary<string, object> Build(IList<ProviderView> views, IList<AgentEvent> events, IList<string> lan, DateTime nowUtc)
        {
            var providers = new List<object>();
            foreach (var v in views)
            {
                var meters = new List<object>();
                foreach (var m in v.Meters)
                    meters.Add(new Dictionary<string, object>
                    {
                        { "key", m.Key },
                        { "label", m.Label },
                        { "shortLabel", m.ShortLabel },
                        { "windowMinutes", m.WindowMinutes > 0 ? (object)m.WindowMinutes : null },
                        { "unlimited", m.Unlimited },
                        { "remaining", m.Unlimited ? null : (object)Math.Round(m.Remaining, 1) },
                        { "estimated", m.UsedApprox },
                        { "resetsAt", Utc(m.ResetsAt) },
                        { "resetEstimated", m.ResetsAt.HasValue && m.ResetApprox },
                        { "runsOutAt", Utc(m.RunsOutAt) },
                        { "value", string.IsNullOrEmpty(m.ValueText) ? null : m.ValueText },
                    });
                bool limited = v.HasData && !v.Unlimited;
                var rc = v.Snap != null ? v.Snap.ResetCredits : null;
                providers.Add(new Dictionary<string, object>
                {
                    { "id", v.Id },
                    { "name", v.Name },
                    { "color", v.Color.ToHex() },
                    { "plan", string.IsNullOrEmpty(v.Plan) ? null : v.Plan },
                    { "hasData", v.HasData },
                    { "active", v.Active },
                    { "stale", v.Stale },
                    { "unlimited", v.Unlimited },
                    { "remaining", limited ? (object)Math.Round(v.Remaining, 1) : null },
                    { "mood", v.HasData ? v.Mood.ToString().ToLowerInvariant() : "unknown" },
                    { "observedAt", Utc(v.Snap != null ? v.Snap.ObservedAt : null) },
                    { "meters", meters },
                    { "resetCredits", rc == null ? null : new Dictionary<string, object> { { "available", rc.Available }, { "nextExpiry", Utc(rc.NextExpiry) } } },
                });
            }
            var ev = new List<object>();
            foreach (var e in (events ?? new List<AgentEvent>()).OrderByDescending(x => x.At).Take(MaxEvents))
                ev.Add(new Dictionary<string, object>
                {
                    { "provider", e.Source }, { "kind", e.Kind }, { "at", Utc(e.At) },
                    { "seconds", e.Seconds >= 0 ? (object)Math.Round(e.Seconds) : null },
                });
            return new Dictionary<string, object>
            {
                { "format", Format },
                { "version", Version },
                { "appVersion", AppInfo.Version },
                { "language", L.Current },
                { "updatedAt", Utc(nowUtc) },
                { "lan", (lan ?? new List<string>()).ToList() },
                { "providers", providers },
                { "events", ev },
            };
        }

        public const int MaxEvents = 10;

        static string Utc(DateTime? t)
        {
            if (!t.HasValue) return null;
            var u = t.Value.Kind == DateTimeKind.Local ? t.Value.ToUniversalTime() : t.Value;
            return u.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture);
        }
    }

    /// <summary>
    /// The phone's encryption (#48). A pairing secret of 32 random bytes, shared once through the QR code, gives three
    /// values by HKDF-SHA256 (RFC 5869, empty salt): the AES-256-GCM key, the relay channel and the access token.
    /// A sealed message is <c>0x01 ‖ nonce (12) ‖ ciphertext ‖ tag (16)</c> with the first byte as associated data —
    /// after the first byte it is exactly CryptoKit's <c>AES.GCM.SealedBox.combined</c>.
    /// </summary>
    static class PhoneCrypto
    {
        public const byte EnvelopeVersion = 1;
        public const int SecretBytes = 32, NonceBytes = 12, TagBytes = 16;
        static readonly byte[] KeyInfo = Encoding.ASCII.GetBytes("SentriPet phone v1 key");
        static readonly byte[] ChannelInfo = Encoding.ASCII.GetBytes("SentriPet phone v1 channel");
        static readonly byte[] TokenInfo = Encoding.ASCII.GetBytes("SentriPet phone v1 token");

        public static byte[] NewSecret() { return RandomNumberGenerator.GetBytes(SecretBytes); }

        public static byte[] Key(byte[] secret) { return HKDF.DeriveKey(HashAlgorithmName.SHA256, secret, 32, new byte[0], KeyInfo); }

        /// <summary>The relay's name for this pairing: 16 bytes as lowercase hex (it tells nothing about the secret).</summary>
        public static string Channel(byte[] secret) { return Convert.ToHexString(HKDF.DeriveKey(HashAlgorithmName.SHA256, secret, 16, new byte[0], ChannelInfo)).ToLowerInvariant(); }

        /// <summary>What the phone shows to read (LAN, relay): 32 bytes as base64url.</summary>
        public static string Token(byte[] secret) { return B64Url(HKDF.DeriveKey(HashAlgorithmName.SHA256, secret, 32, new byte[0], TokenInfo)); }

        // the remote pass (#51): 32 random bytes the phone gets only on the same Wi-Fi; the relay knows only what comes from it
        static readonly byte[] RelayKeyInfo = Encoding.ASCII.GetBytes("SentriPet relay v1 key");
        static readonly byte[] RelayChannelInfo = Encoding.ASCII.GetBytes("SentriPet relay v1 channel");
        static readonly byte[] ReadInfo = Encoding.ASCII.GetBytes("SentriPet relay v1 read");
        static readonly byte[] WriteInfo = Encoding.ASCII.GetBytes("SentriPet relay v1 write");

        /// <summary>The key of the relay's snapshot and of the notifications.</summary>
        public static byte[] RelayKey(byte[] pass) { return HKDF.DeriveKey(HashAlgorithmName.SHA256, pass, 32, new byte[0], RelayKeyInfo); }

        /// <summary>The relay's name for this pass: 16 bytes as lowercase hex.</summary>
        public static string RelayChannel(byte[] pass) { return Convert.ToHexString(HKDF.DeriveKey(HashAlgorithmName.SHA256, pass, 16, new byte[0], RelayChannelInfo)).ToLowerInvariant(); }

        /// <summary>What the phone shows the relay.</summary>
        public static string ReadToken(byte[] pass) { return B64Url(HKDF.DeriveKey(HashAlgorithmName.SHA256, pass, 32, new byte[0], ReadInfo)); }

        /// <summary>What the computer shows the relay.</summary>
        public static string WriteToken(byte[] pass) { return B64Url(HKDF.DeriveKey(HashAlgorithmName.SHA256, pass, 32, new byte[0], WriteInfo)); }

        /// <summary>The SHA-256 of a token as written (its ASCII text), lowercase hex: all the relay keeps of it.</summary>
        public static string TokenHash(string token) { return Convert.ToHexString(SHA256.HashData(Encoding.ASCII.GetBytes(token))).ToLowerInvariant(); }

        public static byte[] Seal(byte[] key, byte[] plaintext, byte[] nonce = null)
        {
            nonce = nonce ?? RandomNumberGenerator.GetBytes(NonceBytes);
            if (nonce.Length != NonceBytes) throw new ArgumentException("nonce");
            var output = new byte[1 + NonceBytes + plaintext.Length + TagBytes];
            output[0] = EnvelopeVersion;
            Array.Copy(nonce, 0, output, 1, NonceBytes);
            var ct = new byte[plaintext.Length];
            var tag = new byte[TagBytes];
            using (var aes = new AesGcm(key, TagBytes)) aes.Encrypt(nonce, plaintext, ct, tag, new[] { EnvelopeVersion });
            Array.Copy(ct, 0, output, 1 + NonceBytes, ct.Length);
            Array.Copy(tag, 0, output, 1 + NonceBytes + ct.Length, TagBytes);
            return output;
        }

        /// <summary>The plaintext, or null when the message is not ours (another key, changed on the way, unknown version).</summary>
        public static byte[] Open(byte[] key, byte[] envelope)
        {
            if (envelope == null || envelope.Length < 1 + NonceBytes + TagBytes || envelope[0] != EnvelopeVersion) return null;
            int ctLen = envelope.Length - 1 - NonceBytes - TagBytes;
            var nonce = new byte[NonceBytes];
            var ct = new byte[ctLen];
            var tag = new byte[TagBytes];
            Array.Copy(envelope, 1, nonce, 0, NonceBytes);
            Array.Copy(envelope, 1 + NonceBytes, ct, 0, ctLen);
            Array.Copy(envelope, 1 + NonceBytes + ctLen, tag, 0, TagBytes);
            var pt = new byte[ctLen];
            try
            {
                using (var aes = new AesGcm(key, TagBytes)) aes.Decrypt(nonce, ct, tag, pt, new[] { EnvelopeVersion });
                return pt;
            }
            catch (CryptographicException) { return null; }
        }

        public static string B64Url(byte[] b) { return Convert.ToBase64String(b).TrimEnd('=').Replace('+', '-').Replace('/', '_'); }

        public static byte[] FromB64Url(string s)
        {
            if (string.IsNullOrEmpty(s)) return null;
            string t = s.Replace('-', '+').Replace('_', '/');
            t += new string('=', (4 - t.Length % 4) % 4);
            try { return Convert.FromBase64String(t); }
            catch (FormatException) { return null; }
        }

        /// <summary>Compares tokens in time that does not depend on where they differ.</summary>
        public static bool SameToken(string a, string b)
        {
            if (a == null || b == null) return false;
            return CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(a), Encoding.ASCII.GetBytes(b));
        }
    }

    /// <summary>
    /// The pairing (#48): the secret in phone.json in the settings folder (not settings.json, which people paste into bug
    /// reports), and the link in the QR code — <c>sentripet://pair?v=1&amp;s=…&amp;n=…&amp;l=…</c>.
    /// </summary>
    class PhonePairing
    {
        public const int LinkVersion = 1;
        public byte[] Secret { get; private set; }
        public DateTime CreatedAt { get; private set; }
        /// <summary>The remote pass (#51) while "away from home" is on: the phone gets it only on the same Wi-Fi.</summary>
        public byte[] RemotePass { get; private set; }
        /// <summary>When a phone last got the snapshot on the same Wi-Fi with this pass (the pass lasts 14 days from then).</summary>
        public DateTime? LanSeenAt { get; private set; }
        DateTime? lanSeenSaved;

        readonly string file;

        public PhonePairing(string file) { this.file = file; }

        public static string DefaultFile { get { return Path.Combine(AppPaths.DataDir, "phone.json"); } }

        public bool Paired { get { return Secret != null; } }

        /// <summary>Reads phone.json (nothing when it is missing or broken: the user pairs again).</summary>
        public PhonePairing Load()
        {
            Secret = null;
            RemotePass = null;
            LanSeenAt = null;
            try
            {
                if (!File.Exists(file)) return this;
                var o = Json.Obj(Json.Parse(File.ReadAllText(file, Encoding.UTF8)));
                var s = PhoneCrypto.FromB64Url(Json.Str(Json.Get(o, "secret")));
                if (s != null && s.Length == PhoneCrypto.SecretBytes)
                {
                    Secret = s;
                    CreatedAt = Json.Date(Json.Get(o, "createdAt")) ?? DateTime.UtcNow;
                    var r = Json.Obj(Json.Get(o, "remote"));
                    var pass = r != null ? PhoneCrypto.FromB64Url(Json.Str(Json.Get(r, "pass"))) : null;
                    if (pass != null && pass.Length == PhoneCrypto.SecretBytes)
                    {
                        RemotePass = pass;
                        LanSeenAt = lanSeenSaved = Json.Date(Json.Get(r, "lanSeenAt"));
                    }
                }
            }
            catch (Exception ex) { Log.Warn("phone.json: " + ex.Message); }
            return this;
        }

        /// <summary>A new secret (and a new remote pass, when there is one): every phone paired before stops getting the numbers.</summary>
        public void Renew(DateTime nowUtc)
        {
            Secret = PhoneCrypto.NewSecret();
            CreatedAt = nowUtc;
            if (RemotePass != null) RemotePass = PhoneCrypto.NewSecret();
            LanSeenAt = lanSeenSaved = null;
            Save();
        }

        /// <summary>Phone sync was turned off: forget the secret.</summary>
        public void Forget()
        {
            Secret = null;
            RemotePass = null;
            LanSeenAt = lanSeenSaved = null;
            try { if (File.Exists(file)) File.Delete(file); }
            catch (Exception ex) { Log.Warn("phone.json: " + ex.Message); }
        }

        /// <summary>"Away from home" was turned on: a remote pass, valid once a phone fetched it on the same Wi-Fi.</summary>
        public void NewRemote()
        {
            if (Secret == null) return;
            RemotePass = PhoneCrypto.NewSecret();
            LanSeenAt = lanSeenSaved = null;
            Save();
        }

        /// <summary>"Away from home" was turned off.</summary>
        public void ForgetRemote()
        {
            if (RemotePass == null) return;
            RemotePass = null;
            LanSeenAt = lanSeenSaved = null;
            Save();
        }

        /// <summary>A phone got the snapshot (with the pass) on the same Wi-Fi: the pass runs 14 days from now.
        /// Written to phone.json at most every ten minutes (phones ask every minute while the app is open).</summary>
        public void SeenOnLan(DateTime nowUtc)
        {
            if (RemotePass == null) return;
            LanSeenAt = nowUtc;
            if (lanSeenSaved.HasValue && nowUtc - lanSeenSaved.Value < TimeSpan.FromMinutes(10)) return;
            lanSeenSaved = nowUtc;
            Save();
        }

        void Save()
        {
            try
            {
                string dir = Path.GetDirectoryName(file);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                var o = new Dictionary<string, object>
                {
                    { "version", 1 },
                    { "secret", PhoneCrypto.B64Url(Secret) },
                    { "createdAt", CreatedAt.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture) },
                };
                if (RemotePass != null)
                    o["remote"] = new Dictionary<string, object>
                    {
                        { "pass", PhoneCrypto.B64Url(RemotePass) },
                        { "lanSeenAt", LanSeenAt.HasValue ? LanSeenAt.Value.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture) : null },
                    };
                string tmp = file + ".tmp";
                File.WriteAllText(tmp, Json.Serialize(o, true), new UTF8Encoding(false));
                if (File.Exists(file)) File.Replace(tmp, file, null);
                else File.Move(tmp, file);
            }
            catch (Exception ex) { Log.Error("phone.json", ex); }
        }

        /// <summary>The QR code's text: the secret, this computer's name and where the phone finds it on the LAN.</summary>
        public static string Link(byte[] secret, string name, IList<string> lan)
        {
            var sb = new StringBuilder("sentripet://pair?v=").Append(LinkVersion);
            sb.Append("&s=").Append(PhoneCrypto.B64Url(secret));
            if (!string.IsNullOrEmpty(name)) sb.Append("&n=").Append(Uri.EscapeDataString(name));
            if (lan != null && lan.Count > 0) sb.Append("&l=").Append(string.Join(",", lan.Select(Uri.EscapeDataString)));
            return sb.ToString();
        }

        /// <summary>The parts of a pairing link (null when it is not one): the phone's side, here for the tests and the docs.</summary>
        public static Dictionary<string, string> Parse(string link)
        {
            const string prefix = "sentripet://pair?";
            if (link == null || !link.StartsWith(prefix, StringComparison.Ordinal)) return null;
            var d = new Dictionary<string, string>();
            foreach (var part in link.Substring(prefix.Length).Split('&'))
            {
                int eq = part.IndexOf('=');
                if (eq > 0) d[part.Substring(0, eq)] = Uri.UnescapeDataString(part.Substring(eq + 1));
            }
            return d;
        }
    }

    /// <summary>This computer's addresses that a phone on the same Wi-Fi can reach.</summary>
    static class Lan
    {
        /// <summary>IPv4 addresses of network adapters that are up and have a gateway (the home or office network), private ranges first, at most three.</summary>
        public static List<string> Addresses(int port)
        {
            var found = new List<IPAddress>();
            try
            {
                foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (ni.OperationalStatus != OperationalStatus.Up || ni.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                    IPInterfaceProperties props;
                    try { props = ni.GetIPProperties(); } catch { continue; }
                    bool gateway = props.GatewayAddresses.Any(g => g.Address.AddressFamily == AddressFamily.InterNetwork && !g.Address.Equals(IPAddress.Any));
                    if (!gateway) continue;
                    foreach (var ua in props.UnicastAddresses)
                        if (ua.Address.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(ua.Address) && !LinkLocal(ua.Address))
                            found.Add(ua.Address);
                }
            }
            catch (Exception ex) { Log.Warn("LAN addresses: " + ex.Message); }
            return found.Distinct().OrderBy(a => Private(a) ? 0 : 1).Take(3)
                        .Select(a => a + ":" + port.ToString(CultureInfo.InvariantCulture)).ToList();
        }

        static bool LinkLocal(IPAddress a) { var b = a.GetAddressBytes(); return b[0] == 169 && b[1] == 254; }

        internal static bool Private(IPAddress a)
        {
            var b = a.GetAddressBytes();
            return b[0] == 10 || (b[0] == 172 && b[1] >= 16 && b[1] <= 31) || (b[0] == 192 && b[1] == 168);
        }
    }
}
