using System;
using System.Globalization;
using System.IO;
using System.Text;

namespace SentriPet
{
    /// <summary>
    /// Grok Build, xAI's terminal coding agent (#46). Its status line carries no quota, but every time it asks xAI for the
    /// credits (each prompt, /usage, its regular refresh) it writes the answer into its own log —
    /// $GROK_HOME/logs/unified.jsonl, by default ~/.grok — as a line with msg "billing: fetched credits config" and
    /// ctx {config: {creditUsagePercent, currentPeriod: {type, start, end}, prepaidBalance: {val}…}, subscriptionTier}.
    /// SentriPet reads the newest such line: no sign-in, no network, nothing else from the log.
    /// </summary>
    class GrokProvider : Provider
    {
        public const string BillingMessage = "billing: fetched credits config";

        /// <summary>Tests: Grok's home folder instead of $GROK_HOME / ~/.grok.</summary>
        internal static string HomeOverride;

        internal static string Home
        {
            get
            {
                if (HomeOverride != null) return HomeOverride;
                string env = Environment.GetEnvironmentVariable("GROK_HOME");
                return string.IsNullOrEmpty(env) ? Path.Combine(AppPaths.Home, ".grok") : env;
            }
        }

        internal static string LogFile { get { return Path.Combine(Home, "logs", "unified.jsonl"); } }

        ActivityWatcher activity;
        long cachedLength = -1;
        DateTime cachedMtime;
        Reading cached;

        internal class Reading
        {
            public DateTime At;
            public string Plan;
            public double? Used;
            public string PeriodType;
            public DateTime? Start, End;
            public long? PrepaidCents;
            public ResetCreditInfo ResetCredits;   // (#44) none today; read the day xAI's answer has them
        }

        public GrokProvider()
        {
            Id = "grok";
            Name = "Grok Build";
            Mascot = "cat";
            Color = Rgba.Hex("#8E9AAF");
        }

        public override int IntervalSeconds { get { return 30; } }

        public override Detection Detect()
        {
            var d = new Detection();
            if (Directory.Exists(Home)) d.Evidence.Add(L.T("Grok Build 資料夾"));
            if (HomeOverride == null && AppPaths.Which("grok") != null) d.Evidence.Add(L.T("grok 指令"));
            d.Installed = d.Evidence.Count > 0;
            if (d.Installed && !File.Exists(LogFile)) d.Hint = L.T("用一次 Grok Build，它就會把額度記下來");
            return d;
        }

        public override Snapshot Fetch(bool force, AppSettings settings)
        {
            if (activity == null) activity = new ActivityWatcher(Path.Combine(Home, "sessions"), "*.jsonl");
            activity.Ensure();
            var r = Read();
            if (r == null || !r.Used.HasValue)
                return Snapshot.Fail(L.T("還沒有額度紀錄：用 Grok Build 問一句話就會出現"));
            return ToSnapshot(r, DateTime.UtcNow, activity.ActiveWithin(60));
        }

        internal static Snapshot ToSnapshot(Reading r, DateTime now, bool active)
        {
            int minutes = WindowOf(r);
            var m = new Meter
            {
                Key = "credits",
                Used = Math.Max(0, Math.Min(100, r.Used.Value)),
                WindowMinutes = minutes,
                ResetsAt = r.End,
                Label = minutes > 0 ? Fmt.WindowLabel(minutes) : L.T("額度"),
                ShortLabel = minutes > 0 ? Fmt.WindowShort(minutes) : L.T("額度"),
            };
            if (m.ResetsAt.HasValue && m.ResetsAt.Value <= now)
            {
                // the period ended since Grok Build last asked: a new one with nothing used (its end a period later)
                m.Used = 0;
                m.WasReset = true;
                if (minutes > 0) while (m.ResetsAt.Value <= now) m.ResetsAt = m.ResetsAt.Value.AddMinutes(minutes);
                else m.ResetsAt = null;
                m.ResetApprox = true;
            }
            var s = new Snapshot
            {
                Plan = string.IsNullOrEmpty(r.Plan) || r.Plan.Length > 30 ? null : r.Plan,
                ObservedAt = r.At,
                Source = L.T("Grok Build 記錄檔"),
                Active = active,
            };
            s.Meters.Add(m);
            string note = L.F("數字是 Grok Build {0} 查到的，用 Grok Build 時才會更新", r.At.ToLocalTime().ToString("M/d HH:mm"));
            if (r.PrepaidCents.HasValue && r.PrepaidCents.Value > 0)
                note += L.T("；") + L.F("預付點數 {0}", "$" + (r.PrepaidCents.Value / 100.0).ToString("0.00", CultureInfo.InvariantCulture));
            s.Note = note;
            if (r.ResetCredits != null) s.SetResetCredits(r.ResetCredits.WithoutExpired(now));
            return s;
        }

        /// <summary>The period's length: from its type (weekly, monthly…), otherwise from its start and end.</summary>
        static int WindowOf(Reading r)
        {
            string t = (r.PeriodType ?? "").ToUpperInvariant();
            if (t.Contains("WEEK")) return 10080;
            if (t.Contains("MONTH")) return 43200;
            if (t.Contains("DAY") || t.Contains("DAILY")) return 1440;
            if (r.Start.HasValue && r.End.HasValue && r.End > r.Start)
            {
                double days = (r.End.Value - r.Start.Value).TotalDays;
                if (Math.Abs(days - 7) < 0.5) return 10080;
                if (days >= 27 && days <= 32) return 43200;
                if (Math.Abs(days - 1) < 0.1) return 1440;
                return (int)Math.Round((r.End.Value - r.Start.Value).TotalMinutes);
            }
            return 0;
        }

        /// <summary>The newest credits line in Grok's log; read again only when the file changed.</summary>
        Reading Read()
        {
            try
            {
                var fi = new FileInfo(LogFile);
                if (!fi.Exists) return null;
                if (fi.Length == cachedLength && fi.LastWriteTimeUtc == cachedMtime) return cached;
                var r = Newest(LogFile);
                cachedLength = fi.Length;
                cachedMtime = fi.LastWriteTimeUtc;
                if (r != null) cached = r;
                return cached;
            }
            catch (Exception ex)
            {
                Log.Warn("grok log: " + ex.Message);
                return cached;
            }
        }

        /// <summary>Reads the log backwards in 256 KB steps (it is kept under 5 MB) until a credits line turns up.</summary>
        internal static Reading Newest(string path)
        {
            const int step = 256 * 1024;
            using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            {
                long end = fs.Length;
                string carry = "";
                long read = 0;
                while (end > 0 && read < 6 * 1024 * 1024)
                {
                    long start = Math.Max(0, end - step);
                    var buf = new byte[end - start];
                    fs.Seek(start, SeekOrigin.Begin);
                    int got = 0;
                    while (got < buf.Length)
                    {
                        int n = fs.Read(buf, got, buf.Length - got);
                        if (n <= 0) break;
                        got += n;
                    }
                    read += got;
                    string chunk = Encoding.UTF8.GetString(buf, 0, got) + carry;
                    var lines = chunk.Split('\n');
                    // the first piece may be the end of a line that starts further back: keep it for the next step
                    int first = start > 0 ? 1 : 0;
                    for (int i = lines.Length - 1; i >= first; i--)
                    {
                        if (lines[i].IndexOf(BillingMessage, StringComparison.Ordinal) < 0) continue;
                        var r = Parse(lines[i]);
                        if (r != null) return r;
                    }
                    carry = start > 0 ? lines[0] : "";
                    end = start;
                }
            }
            return null;
        }

        /// <summary>One log line → the reading, or null when it is not a credits line.</summary>
        internal static Reading Parse(string line)
        {
            var o = Json.TryParse(line.Trim());
            if (Json.Str(Json.Get(o, "msg")) != BillingMessage) return null;
            var ctx = Json.Get(o, "ctx");
            var cfg = Json.Get(ctx, "config");
            if (Json.Obj(cfg) == null) return null;
            var r = new Reading
            {
                At = Json.Date(Json.Get(o, "ts")) ?? DateTime.UtcNow,
                Plan = Json.Str(Json.Get(ctx, "subscriptionTier")),
                Used = Json.Num(Json.Get(cfg, "creditUsagePercent")),
            };
            var period = Json.Get(cfg, "currentPeriod");
            r.PeriodType = Json.Str(Json.Get(period, "type"));
            r.Start = Json.Date(Json.Get(period, "start") ?? Json.Get(cfg, "billingPeriodStart"));
            r.End = Json.Date(Json.Get(period, "end") ?? Json.Get(cfg, "billingPeriodEnd"));
            if (!r.Used.HasValue)
            {
                // the older shape: cents used against the monthly allowance
                var used = Json.Num(Json.Get(Json.Get(cfg, "used"), "val"));
                var limit = Json.Num(Json.Get(Json.Get(cfg, "monthlyLimit"), "val"));
                if (limit.HasValue && limit.Value > 0) r.Used = 100.0 * (used ?? 0) / limit.Value;
            }
            r.ResetCredits = ResetCreditInfo.Find(ctx, r.At);
            if (Json.Obj(Json.Get(cfg, "prepaidBalance")) != null)
                r.PrepaidCents = (long)(Json.Num(Json.Get(Json.Get(cfg, "prepaidBalance"), "val")) ?? 0);
            return r;
        }

        public override void Dispose()
        {
            if (activity != null) activity.Dispose();
        }
    }
}
