using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace SentriPet
{
    /// <summary>
    /// The remote pass (#51): 32 random bytes the phone gets only inside the snapshot served on the same Wi-Fi. It lasts
    /// <see cref="Days"/> days from the last time a phone got it there; the relay knows only the values derived from it.
    /// </summary>
    sealed class RemotePass
    {
        public const int Days = 14;

        public readonly byte[] Pass;
        public readonly byte[] Key;
        public readonly string Channel, Read, Write, ReadHash;

        public RemotePass(byte[] pass)
        {
            Pass = pass;
            Key = PhoneCrypto.RelayKey(pass);
            Channel = PhoneCrypto.RelayChannel(pass);
            Read = PhoneCrypto.ReadToken(pass);
            Write = PhoneCrypto.WriteToken(pass);
            ReadHash = PhoneCrypto.TokenHash(Read);
        }
    }

    /// <summary>
    /// Talks to the encrypted relay (docs/phone-sync.md, "Away from home"): uploads the sealed snapshot, sends sealed
    /// notifications and deletes a channel. One request at a time on a background thread; a newer snapshot replaces one
    /// still waiting, a notification older than five minutes is dropped, and the relay's "too soon" (429) is respected.
    /// </summary>
    class RelayClient : IDisposable
    {
        /// <summary>SentriPet's own relay. Empty until it is deployed; until then only a relay of one's own (settings.json
        /// "phoneRelay") can be used.</summary>
        public const string Official = "";

        static readonly TimeSpan NotificationLifetime = TimeSpan.FromMinutes(5);
        static readonly TimeSpan Backoff = TimeSpan.FromMinutes(1);

        readonly HttpClient http;
        readonly object gate = new object();
        readonly Queue<Job> notifications = new Queue<Job>();
        readonly Queue<Job> deletes = new Queue<Job>();
        Job snapshot;
        bool busy;
        DateTime retryAt = DateTime.MinValue;
        volatile bool disposed;

        public string BaseUrl { get; private set; }
        /// <summary>When the last snapshot reached the relay (the settings page shows it).</summary>
        public DateTime? LastUploadUtc { get; private set; }
        /// <summary>The last failure, cleared by the next success.</summary>
        public string LastError { get; private set; }
        public int Uploads, Notifications, Deletes, Failures;

        sealed class Job
        {
            public string Kind;        // snapshot, notify, delete
            public RemotePass Pass;
            public byte[] Body;
            public string Header;      // the expiry (snapshot) or the notification kind
            public DateTime QueuedUtc;
            public int Tries;
        }

        public RelayClient(string baseUrl, HttpMessageHandler handler = null)
        {
            BaseUrl = Normalize(baseUrl);
            http = handler != null ? new HttpClient(handler) : new HttpClient();
            http.Timeout = TimeSpan.FromSeconds(20);
            http.DefaultRequestHeaders.UserAgent.ParseAdd(AppInfo.Name + "/" + AppInfo.Version);
        }

        /// <summary>The relay's address without a trailing slash, or null when it is not https (plain http only on this
        /// computer, for a relay run locally).</summary>
        public static string Normalize(string url)
        {
            if (string.IsNullOrWhiteSpace(url)) return null;
            Uri u;
            if (!Uri.TryCreate(url.Trim(), UriKind.Absolute, out u)) return null;
            bool local = u.IsLoopback;
            if (u.Scheme != Uri.UriSchemeHttps && !(u.Scheme == Uri.UriSchemeHttp && local)) return null;
            if (!string.IsNullOrEmpty(u.Query) || !string.IsNullOrEmpty(u.Fragment) || !string.IsNullOrEmpty(u.UserInfo)) return null;
            return u.GetLeftPart(UriPartial.Path).TrimEnd('/');
        }

        /// <summary>Upload this sealed snapshot (replacing one that still waits).</summary>
        public void Snapshot(RemotePass pass, byte[] sealedSnapshot, DateTime expiresUtc)
        {
            string expires = ((long)(expiresUtc - DateTime.UnixEpoch).TotalSeconds).ToString(CultureInfo.InvariantCulture);
            lock (gate) snapshot = new Job { Kind = "snapshot", Pass = pass, Body = sealedSnapshot, Header = expires, QueuedUtc = DateTime.UtcNow };
            Kick();
        }

        /// <summary>Send this sealed notification to the phones that want its kind.</summary>
        public void Notify(RemotePass pass, byte[] sealedNotification, string kind)
        {
            lock (gate)
            {
                while (notifications.Count >= 20) notifications.Dequeue();
                notifications.Enqueue(new Job { Kind = "notify", Pass = pass, Body = sealedNotification, Header = kind, QueuedUtc = DateTime.UtcNow });
            }
            Kick();
        }

        /// <summary>Delete everything about this pass on the relay (a waiting snapshot of the same pass is dropped).</summary>
        public void Delete(RemotePass pass)
        {
            lock (gate)
            {
                if (snapshot != null && snapshot.Pass.Channel == pass.Channel) snapshot = null;
                deletes.Enqueue(new Job { Kind = "delete", Pass = pass, QueuedUtc = DateTime.UtcNow });
            }
            Kick();
        }

        /// <summary>Try again what waits (called on every update; nothing happens while the relay asked to wait).</summary>
        public void Kick()
        {
            if (disposed) return;
            lock (gate)
            {
                if (busy || !Pending()) return;
                busy = true;
            }
            Task.Run(async () =>
            {
                try { while (!disposed && await Next().ConfigureAwait(false)) { } }
                catch (Exception ex) { Log.Warn("relay: " + ex.Message); }
                finally { lock (gate) busy = false; }
            });
        }

        /// <summary>Waits until nothing more can be sent right now (tests).</summary>
        public bool WaitIdle(int timeoutMs)
        {
            var end = DateTime.UtcNow.AddMilliseconds(timeoutMs);
            while (DateTime.UtcNow < end)
            {
                lock (gate) if (!busy && !(Pending() && DateTime.UtcNow >= retryAt)) return true;
                Thread.Sleep(10);
            }
            return false;
        }

        bool Pending() { return snapshot != null || notifications.Count > 0 || deletes.Count > 0; }

        async Task<bool> Next()
        {
            Job job;
            lock (gate)
            {
                if (DateTime.UtcNow < retryAt) return false;
                while (notifications.Count > 0 && DateTime.UtcNow - notifications.Peek().QueuedUtc > NotificationLifetime) notifications.Dequeue();
                job = deletes.Count > 0 ? deletes.Peek() : notifications.Count > 0 ? notifications.Peek() : snapshot;
                if (job == null) return false;
            }
            int status = 0;
            TimeSpan? wait = null;
            try
            {
                using (var request = Request(job))
                using (var response = await http.SendAsync(request).ConfigureAwait(false))
                {
                    status = (int)response.StatusCode;
                    wait = response.Headers.RetryAfter != null ? response.Headers.RetryAfter.Delta : null;
                }
            }
            catch (Exception ex) when (ex is HttpRequestException || ex is TaskCanceledException || ex is OperationCanceledException)
            {
                LastError = ex.Message;
            }
            lock (gate)
            {
                bool done = status >= 200 && status < 300;
                // 4xx other than "too soon": the relay will not take it again (wrong token, too big, push not set up)
                bool refused = status >= 400 && status < 500 && status != 429;
                if (done)
                {
                    LastError = null;
                    if (job.Kind == "snapshot") { Uploads++; LastUploadUtc = DateTime.UtcNow; }
                    else if (job.Kind == "notify") Notifications++;
                    else Deletes++;
                }
                else
                {
                    Failures++;
                    if (status != 0) LastError = "HTTP " + status;
                    if (refused) Log.Warn("relay: " + job.Kind + " refused (" + status + ")");
                }
                job.Tries++;
                bool drop = done || refused || (job.Kind != "snapshot" && job.Tries >= 3);
                if (drop)
                {
                    if (job.Kind == "delete") { if (deletes.Count > 0 && deletes.Peek() == job) deletes.Dequeue(); }
                    else if (job.Kind == "notify") { if (notifications.Count > 0 && notifications.Peek() == job) notifications.Dequeue(); }
                    else if (snapshot == job) snapshot = null;
                }
                if (!done && !refused) retryAt = DateTime.UtcNow + (status == 429 ? (wait ?? TimeSpan.FromSeconds(30)) : Backoff);
                return Pending() && DateTime.UtcNow >= retryAt;
            }
        }

        HttpRequestMessage Request(Job job)
        {
            string path = BaseUrl + "/v1/c/" + job.Pass.Channel;
            HttpRequestMessage r;
            if (job.Kind == "snapshot")
            {
                r = new HttpRequestMessage(HttpMethod.Put, path + "/snapshot") { Content = Bytes(job.Body) };
                r.Headers.Add("X-SentriPet-Read", job.Pass.ReadHash);
                r.Headers.Add("X-SentriPet-Expires", job.Header);
            }
            else if (job.Kind == "notify")
            {
                r = new HttpRequestMessage(HttpMethod.Post, path + "/notify") { Content = Bytes(job.Body) };
                r.Headers.Add("X-SentriPet-Kind", job.Header);
            }
            else r = new HttpRequestMessage(HttpMethod.Delete, path);
            r.Headers.Authorization = new AuthenticationHeaderValue("Bearer", job.Pass.Write);
            return r;
        }

        static ByteArrayContent Bytes(byte[] b)
        {
            var c = new ByteArrayContent(b);
            c.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
            return c;
        }

        public void Dispose()
        {
            disposed = true;
            http.Dispose();
        }
    }
}
