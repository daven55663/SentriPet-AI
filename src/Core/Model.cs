using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace SentriPet
{
    /// <summary>One usage window, e.g. "5 hours" or "weekly".</summary>
    class Meter
    {
        public string Key;
        public string Label;          // 5 小時
        public string ShortLabel;     // 5h
        public double Used;           // 0..100
        public bool UsedApprox;       // Used includes an estimate on top of the last real reading
        public DateTime? ResetsAt;    // UTC
        public bool ResetApprox;      // reset time is an estimate
        public int WindowMinutes;
        public bool Unlimited;
        public string ValueText;      // optional, e.g. "250 / 300"
        public bool WasReset;         // window rolled over after the data was observed
        public DateTime? RunsOutAt;   // UTC: runs out before its reset at the recent pace (#15, see UsageHistory)

        public double Remaining
        {
            get { return Unlimited ? 100 : Math.Max(0, Math.Min(100, 100 - Used)); }
        }

        public Meter Clone() { return (Meter)MemberwiseClone(); }
    }

    /// <summary>The latest known usage for one provider.</summary>
    class Snapshot
    {
        public List<Meter> Meters = new List<Meter>();
        public string Plan;
        public DateTime? ObservedAt;   // UTC time the numbers were measured
        public string Source;          // human readable data source
        public string Error;           // set when nothing usable was found
        public string Note;            // extra info line
        public bool Offline;           // local service not running → hide from widget
        public bool Active;            // the AI is working right now
        public bool Stale;             // numbers are old
        public ResetCreditInfo ResetCredits;   // (#44) official credits that reset the limits early, when the AI tells

        public Snapshot Clone()
        {
            var s = (Snapshot)MemberwiseClone();
            s.Meters = Meters.Select(m => m.Clone()).ToList();
            return s;
        }

        public static Snapshot Fail(string error)
        {
            return new Snapshot { Error = error };
        }

        /// <summary>(#44) Sets the reset credits and says them on the card ("重置券 2 張（最早 12/13 到期）").</summary>
        public void SetResetCredits(ResetCreditInfo rc)
        {
            ResetCredits = rc;
            string text = rc != null ? rc.Describe() : null;
            if (text != null && (Note == null || !Note.Contains(text))) Note = Note == null ? text : Note + L.T("；") + text;
        }
    }

    /// <summary>
    /// Credits that reset an account's limits on the spot (#44): Codex hands some out ("Full reset (Weekly + 5 hr)", each
    /// with an expiry date). SentriPet only reads them — spending one is the AI's own command.
    /// </summary>
    class ResetCreditInfo
    {
        public int Available;
        public bool HasDetails;   // the expiry dates were asked for (Codex looks them up separately)
        public List<ResetCredit> Credits = new List<ResetCredit>();   // available ones, soonest expiry first; may be fewer than Available
        public DateTime ObservedAt;

        /// <summary>When the first of them expires (null when unknown or never).</summary>
        public DateTime? NextExpiry
        {
            get { return Credits.Where(c => c.ExpiresAt.HasValue).Select(c => c.ExpiresAt).OrderBy(x => x).FirstOrDefault(); }
        }

        public bool Manual;       // entered by the user in the settings, because the AI doesn't tell

        /// <summary>"重置券 2 張（最早 12/13 05:05 到期）" — for the hover card.</summary>
        public string Describe()
        {
            if (Available <= 0) return null;
            var next = NextExpiry;
            if (Manual) return next.HasValue ? L.F("重置券 {0} 張（手動登記，最早 {1} 到期）", Available, Fmt.When(next)) : L.F("重置券 {0} 張（手動登記）", Available);
            return next.HasValue ? L.F("重置券 {0} 張（最早 {1} 到期）", Available, Fmt.When(next)) : L.F("重置券 {0} 張", Available);
        }

        static readonly string[] Keys =
        {
            "ratelimitresetcredits", "resetcredits", "resetcredit", "resetvouchers", "resetvoucher", "resettickets", "resetticket",
            "resettokens", "freeresets", "limitresets", "availableresets", "resetsavailable",
        };

        /// <summary>
        /// Reset credits wherever an AI's own data mentions them — a status line, a cache, a log, a plugin's answer: a key
        /// like rateLimitResetCredits, reset_credits, reset_vouchers or free_resets holding a number, a list, or
        /// {availableCount | available | count | remaining, credits | items: [{expiresAt…}]}. Only Codex says so today; the
        /// others are read the same way the day they do. Searched six levels deep. Null when nothing says (not 0).
        /// </summary>
        public static ResetCreditInfo Find(object root, DateTime observed)
        {
            return Find(root, observed, 0);
        }

        static ResetCreditInfo Find(object o, DateTime observed, int depth)
        {
            if (o == null || depth > 6) return null;
            var obj = Json.Obj(o);
            if (obj != null)
            {
                foreach (var kv in obj)
                {
                    if (Array.IndexOf(Keys, kv.Key.Replace("_", "").Replace("-", "").ToLowerInvariant()) < 0) continue;
                    var r = FromValue(kv.Value, observed);
                    if (r != null) return r;
                }
                foreach (var kv in obj)
                {
                    var r = Find(kv.Value, observed, depth + 1);
                    if (r != null) return r;
                }
                return null;
            }
            var arr = Json.Arr(o);
            if (arr != null)
                foreach (var x in arr)
                {
                    var r = Find(x, observed, depth + 1);
                    if (r != null) return r;
                }
            return null;
        }

        static object First(object o, params string[] keys)
        {
            foreach (var k in keys)
            {
                var v = Json.Get(o, k);
                if (v != null) return v;
            }
            return null;
        }

        /// <summary>The value under a reset-credit key: a number, a list of credits, or an object with either.</summary>
        internal static ResetCreditInfo FromValue(object v, DateTime observed)
        {
            if (v is string) return null;
            var n = Json.Num(v);
            if (n.HasValue) return new ResetCreditInfo { Available = Math.Max(0, (int)n.Value), ObservedAt = observed };
            var list = Json.Arr(v);
            double? count = null;
            if (list == null)
            {
                if (Json.Obj(v) == null) return null;
                count = Json.Num(First(v, "availableCount", "available_count", "available", "count", "remaining"));
                list = Json.Arr(First(v, "credits", "items", "vouchers", "list"));
                if (!count.HasValue && list == null) return null;
            }
            var info = new ResetCreditInfo { ObservedAt = observed, HasDetails = list != null };
            if (list != null)
                foreach (var c in list)
                {
                    if (Json.Obj(c) == null) continue;
                    string status = Json.Str(First(c, "status", "state"));
                    if (status != null && !string.Equals(status, "available", StringComparison.OrdinalIgnoreCase) &&
                        !string.Equals(status, "active", StringComparison.OrdinalIgnoreCase)) continue;
                    string title = Json.Str(First(c, "title", "name", "label"));
                    info.Credits.Add(new ResetCredit
                    {
                        Title = title != null && title.Length <= 80 ? title : null,
                        GrantedAt = Json.Date(First(c, "grantedAt", "granted_at", "createdAt", "created_at", "issuedAt", "issued_at")) ?? observed,
                        ExpiresAt = Json.Date(First(c, "expiresAt", "expires_at", "expiry", "expires", "expiration", "expirationDate", "expiration_date")),
                    });
                }
            info.Available = count.HasValue ? Math.Max(0, (int)count.Value) : info.Credits.Count;
            info.Credits = info.Credits.OrderBy(c => c.ExpiresAt ?? DateTime.MaxValue).ToList();
            return info;
        }

        /// <summary>For the files SentriPet keeps (the status lines' numbers).</summary>
        public Dictionary<string, object> ToJson()
        {
            return new Dictionary<string, object>
            {
                { "available", Available }, { "details", HasDetails }, { "observedAt", ObservedAt },
                { "credits", Credits.Select(c => (object)new Dictionary<string, object> { { "title", c.Title }, { "grantedAt", c.GrantedAt }, { "expiresAt", c.ExpiresAt } }).ToList() },
            };
        }

        public static ResetCreditInfo FromJson(object o)
        {
            var n = Json.Num(Json.Get(o, "available"));
            if (!n.HasValue) return null;
            var info = new ResetCreditInfo { Available = (int)n.Value, HasDetails = Json.Bool(Json.Get(o, "details")) ?? false, ObservedAt = Json.Date(Json.Get(o, "observedAt")) ?? DateTime.UtcNow };
            var arr = Json.Arr(Json.Get(o, "credits"));
            if (arr != null)
                foreach (var c in arr)
                    info.Credits.Add(new ResetCredit { Title = Json.Str(Json.Get(c, "title")), GrantedAt = Json.Date(Json.Get(c, "grantedAt")) ?? info.ObservedAt, ExpiresAt = Json.Date(Json.Get(c, "expiresAt")) });
            return info;
        }

        /// <summary>Without the credits that expired by <paramref name="now"/> (the AI hasn't been asked since).</summary>
        public ResetCreditInfo WithoutExpired(DateTime now)
        {
            if (!Credits.Any(c => c.ExpiresAt.HasValue && c.ExpiresAt.Value <= now)) return this;
            var left = Credits.Where(c => !c.ExpiresAt.HasValue || c.ExpiresAt.Value > now).ToList();
            return new ResetCreditInfo { Available = Math.Max(0, Available - (Credits.Count - left.Count)), HasDetails = HasDetails, Credits = left, ObservedAt = ObservedAt, Manual = Manual };
        }
    }

    class ResetCredit
    {
        public string Title;          // as the AI's server wrote it (not translated)
        public DateTime GrantedAt;    // UTC
        public DateTime? ExpiresAt;   // UTC, null = doesn't expire
    }

    /// <summary>(#44) A reset credit the user entered for an AI that doesn't tell its own (Settings → AI services).</summary>
    class ManualResetCredit
    {
        public string Provider;
        public DateTime AddedAt;      // UTC
        public DateTime? ExpiresAt;   // UTC, null = doesn't expire

        static readonly Regex DateRx = new Regex(@"^(?:(?<y>\d{4})[-/.])?(?<mo>\d{1,2})[-/.](?<d>\d{1,2})(?:\s+(?<h>\d{1,2}):(?<mi>\d{2}))?$");

        /// <summary>
        /// "12/31", "2026-12-31", "2026/12/31 18:00" → that day (local time) at 23:59 or the time given, as UTC; "" → no
        /// expiry. Without a year it is the next such day. False when it can't be read or has passed.
        /// </summary>
        public static bool TryParseExpiry(string text, DateTime nowLocal, out DateTime? utc)
        {
            utc = null;
            text = (text ?? "").Trim();
            if (text.Length == 0) return true;
            var m = DateRx.Match(text);
            if (!m.Success) return false;
            int mo = int.Parse(m.Groups["mo"].Value, CultureInfo.InvariantCulture), d = int.Parse(m.Groups["d"].Value, CultureInfo.InvariantCulture);
            int h = m.Groups["h"].Success ? int.Parse(m.Groups["h"].Value, CultureInfo.InvariantCulture) : 23;
            int mi = m.Groups["mi"].Success ? int.Parse(m.Groups["mi"].Value, CultureInfo.InvariantCulture) : 59;
            bool yearGiven = m.Groups["y"].Success;
            int y = yearGiven ? int.Parse(m.Groups["y"].Value, CultureInfo.InvariantCulture) : nowLocal.Year;
            if (mo < 1 || mo > 12 || d < 1 || d > DateTime.DaysInMonth(y, mo) || h > 23 || mi > 59) return false;
            var local = new DateTime(y, mo, d, h, mi, 0, DateTimeKind.Local);
            if (!yearGiven && local <= nowLocal && d <= DateTime.DaysInMonth(y + 1, mo)) local = local.AddYears(1);
            if (local <= nowLocal) return false;
            utc = local.ToUniversalTime();
            return true;
        }
    }

    class Detection
    {
        public bool Installed;
        public bool UsageSupported = true;
        public List<string> Evidence = new List<string>();
        public string Hint;

        public string EvidenceText
        {
            get { return Evidence.Count == 0 ? L.T("未偵測到") : string.Join(" · ", Evidence.Distinct()); }
        }
    }

    enum Mood { Great, Good, Worried, Critical, Empty, Unknown }

    /// <summary>Everything a theme needs to draw one provider.</summary>
    class ProviderView
    {
        public string Id;
        public string Name;
        public string Mascot;
        public Rgba Color;
        public Snapshot Snap;
        public List<Meter> Meters = new List<Meter>();
        public Meter Primary;         // most constrained window (drives the mood)
        public Meter Secondary;       // second window (if any)
        public double Remaining;      // primary remaining (100 when unlimited / unknown)
        public Meter Headline;        // the big number: the short (5-hour) window when there is one
        public double HeadlineRemaining;
        public Meter UseIt;           // a weekly/monthly window that resets soon with quota left over
        public int UseItLevel;        // 0 none · 1 last 2 days · 2 last day · 3 last hours
        public Mood Mood;
        public bool HasData;
        public bool Stale;
        public bool Active;
        public bool Unlimited;
        public string Plan;
        public string Error;
        public string StatusText;

        public Rgba Dark { get { return Color.Darken(0.35); } }
        public Rgba Light { get { return Color.Lighten(0.55); } }

        /// <summary>
        /// The window a one-line "↻ resets in …" status talks about: the one that is nearly used up (it is what
        /// blocks you), otherwise the headline window, otherwise the next window that is counting down.
        /// </summary>
        public Meter ResetMeter
        {
            get
            {
                if (Primary != null && !Primary.Unlimited && Primary.ResetsAt.HasValue && Primary.Remaining < 12) return Primary;
                if (Headline != null && Headline.ResetsAt.HasValue) return Headline;
                return Meters.FirstOrDefault(m => !m.Unlimited && m.ResetsAt.HasValue) ?? Headline;
            }
        }

        /// <summary>"5h " / "週 " when there is more than one window, so a one-line status says which one it means.</summary>
        public string LabelOf(Meter m)
        {
            return m != null && Meters.Count > 1 && !string.IsNullOrEmpty(m.ShortLabel) ? m.ShortLabel + " " : "";
        }

        /// <summary>"Claude 5h 100% 週 61%" — every window, for the tray tooltip and the menu.</summary>
        public string Summary
        {
            get
            {
                if (!HasData) return Name + " ?";
                if (Unlimited) return Name + " ∞";
                return Name + " " + string.Join(" ", Meters.Take(2).Select(m => LabelOf(m) + (m.Unlimited ? "∞" : Fmt.Pct(m.Remaining))));
            }
        }

        public static Mood MoodFor(double remaining)
        {
            if (remaining >= 60) return Mood.Great;
            if (remaining >= 30) return Mood.Good;
            if (remaining >= 12) return Mood.Worried;
            if (remaining > 0.5) return Mood.Critical;
            return Mood.Empty;
        }

        /// <summary>
        /// "Use it or lose it": how urgently the left-over quota of a weekly/monthly window should be spent
        /// before it resets. 3 = last 6 hours (≥5% left), 2 = last day (≥10%), 1 = last 2 days (≥30%).
        /// Short windows (5 hours, daily) come back too soon to be worth nagging about.
        /// </summary>
        public static int UseItLevelFor(Meter m, DateTime nowUtc)
        {
            if (m == null || m.Unlimited || m.WindowMinutes < 3 * 1440 || !m.ResetsAt.HasValue) return 0;
            double hours = (m.ResetsAt.Value - nowUtc).TotalHours;
            double left = m.Remaining;
            if (hours <= 0) return 0;
            if (hours <= 6 && left >= 5) return 3;
            if (hours <= 24 && left >= 10) return 2;
            if (hours <= 48 && left >= 30) return 1;
            return 0;
        }
    }

    static class Fmt
    {
        static readonly string[] WeekDays = { L.N("週日"), L.N("週一"), L.N("週二"), L.N("週三"), L.N("週四"), L.N("週五"), L.N("週六") };

        /// <summary>"週四" / "Thu".</summary>
        public static string WeekDay(DayOfWeek d)
        {
            return L.T(WeekDays[(int)d]);
        }

        public static string Pct(double v)
        {
            return Math.Round(v).ToString("0", CultureInfo.InvariantCulture) + "%";
        }

        /// <summary>Compact Chinese countdown: 2天3時 / 4時12分 / 12分 / 45秒.</summary>
        public static string Countdown(DateTime? resetUtc) { return Countdown(resetUtc, DateTime.UtcNow); }

        /// <summary>The countdown as seen at <paramref name="nowUtc"/> (tests pass a fixed moment, so a slow machine can't tick a second off).</summary>
        public static string Countdown(DateTime? resetUtc, DateTime nowUtc)
        {
            if (!resetUtc.HasValue) return "—";
            var d = resetUtc.Value - nowUtc;
            if (d.TotalSeconds <= 0) return L.T("即將重置");
            if (d.TotalDays >= 1) return L.F("{0}天{1}時", (int)d.TotalDays, d.Hours);
            if (d.TotalHours >= 1) return L.F("{0}時{1}分", (int)d.TotalHours, d.Minutes.ToString("00"));
            if (d.TotalMinutes >= 1) return L.F("{0}分{1}秒", d.Minutes, d.Seconds.ToString("00"));
            return L.F("{0}秒", d.Seconds);
        }

        /// <summary>Clock style countdown: 02:13:45 or 3d 04:12.</summary>
        public static string Clock(DateTime? resetUtc) { return Clock(resetUtc, DateTime.UtcNow); }

        /// <summary>The clock countdown as seen at <paramref name="nowUtc"/>.</summary>
        public static string Clock(DateTime? resetUtc, DateTime nowUtc)
        {
            if (!resetUtc.HasValue) return "--:--:--";
            var d = resetUtc.Value - nowUtc;
            if (d.TotalSeconds <= 0) return "00:00:00";
            if (d.TotalDays >= 1) return (int)d.TotalDays + "d " + d.Hours.ToString("00") + ":" + d.Minutes.ToString("00");
            return ((int)d.TotalHours).ToString("00") + ":" + d.Minutes.ToString("00") + ":" + d.Seconds.ToString("00");
        }

        /// <summary>今天 15:00 / 明天 04:00 / 週四 23:00 / 10/1 00:00.</summary>
        public static string When(DateTime? utc)
        {
            if (!utc.HasValue) return L.T("未知");
            var t = utc.Value.ToLocalTime();
            var today = DateTime.Now.Date;
            string hm = t.ToString("HH:mm");
            if (t.Date == today) return L.F("今天 {0}", hm);
            if (t.Date == today.AddDays(1)) return L.F("明天 {0}", hm);
            if (t.Date > today && t.Date < today.AddDays(7)) return L.T(WeekDays[(int)t.DayOfWeek]) + " " + hm;
            return t.Month + "/" + t.Day + " " + hm;
        }

        /// <summary>A number of tokens: 1.2 萬 / 3,456 萬 / 3.4 億 (Chinese, Japanese, Korean count in ten-thousands) or 12K / 34M / 3.4B.</summary>
        public static string Tokens(double n)
        {
            var ci = CultureInfo.InvariantCulture;
            if (n < 0) n = 0;
            if (L.Current == "en")
            {
                if (n >= 1e9) return (n / 1e9).ToString(n >= 1e10 ? "0" : "0.#", ci) + "B";
                if (n >= 1e6) return (n / 1e6).ToString(n >= 1e7 ? "0" : "0.#", ci) + "M";
                if (n >= 1e3) return (n / 1e3).ToString(n >= 1e4 ? "0" : "0.#", ci) + "K";
                return n.ToString("0", ci);
            }
            string wan = L.T("萬"), yi = L.T("億");
            string space = L.Current == "ko" ? "" : " ";
            if (n >= 1e8) return (n / 1e8).ToString(n >= 1e10 ? "#,0" : "0.#", ci) + space + yi;
            if (n >= 1e4) return (n / 1e4).ToString(n >= 1e6 ? "#,0" : "0.#", ci) + space + wan;
            return n.ToString("#,0", ci);
        }

        /// <summary>
        /// A model's short name: claude-opus-5-5 → Opus 5.5, claude-sonnet-4-5-20250929 → Sonnet 4.5,
        /// claude-3-5-haiku-20241022 → Haiku 3.5, gpt-6-astra → GPT-6 Astra; anything else as it is.
        /// </summary>
        public static string ModelName(string id)
        {
            if (string.IsNullOrEmpty(id)) return id;
            var parts = id.Split('-').Where(p => !(p.Length == 8 && p.All(char.IsDigit))).ToList();   // (no date)
            if (parts.Count >= 2 && parts[0].Equals("claude", StringComparison.OrdinalIgnoreCase))
            {
                var words = parts.Skip(1).Where(p => !p.All(char.IsDigit)).ToList();
                var numbers = parts.Skip(1).Where(p => p.All(char.IsDigit)).ToList();
                if (words.Count == 1 && numbers.Count > 0)
                    return char.ToUpperInvariant(words[0][0]) + words[0].Substring(1) + " " + string.Join(".", numbers);
            }
            if (parts.Count >= 2 && parts[0].Equals("gpt", StringComparison.OrdinalIgnoreCase))
                return "GPT-" + parts[1] + string.Concat(parts.Skip(2).Select(p => " " + char.ToUpperInvariant(p[0]) + p.Substring(1)));
            return id;
        }

        /// <summary>US dollars: $1,234 / $12.34 / $0.05.</summary>
        public static string Usd(double v)
        {
            var ci = CultureInfo.InvariantCulture;
            return "$" + (v >= 100 ? v.ToString("#,0", ci) : v.ToString("0.00", ci));
        }

        /// <summary>How long something took: 45秒 / 3分12秒 / 1時05分.</summary>
        public static string Span(double seconds)
        {
            var d = TimeSpan.FromSeconds(Math.Max(0, seconds));
            if (d.TotalHours >= 1) return L.F("{0}時{1}分", (int)d.TotalHours, d.Minutes.ToString("00"));
            if (d.TotalMinutes >= 1) return L.F("{0}分{1}秒", d.Minutes, d.Seconds.ToString("00"));
            return L.F("{0}秒", d.Seconds);
        }

        public static string Ago(DateTime? utc)
        {
            if (!utc.HasValue) return L.T("未知");
            var d = DateTime.UtcNow - utc.Value;
            if (d.TotalSeconds < 60) return L.T("剛剛");
            if (d.TotalMinutes < 60) return L.F("{0} 分鐘前", (int)d.TotalMinutes);
            if (d.TotalHours < 24) return L.F("{0} 小時前", (int)d.TotalHours);
            return L.F("{0} 天前", (int)d.TotalDays);
        }

        public static string WindowLabel(int minutes)
        {
            if (minutes <= 0) return L.T("額度");
            if (minutes == 10080) return L.T("每週");
            if (minutes == 1440) return L.T("每日");
            if (minutes >= 40000 && minutes <= 46000) return L.T("每月");
            if (minutes % 1440 == 0) return L.F("{0} 天", minutes / 1440);
            if (minutes % 60 == 0) return L.F("{0} 小時", minutes / 60);
            if (minutes > 60 && minutes % 60 >= 55) return L.F("{0} 小時", minutes / 60 + 1);
            return L.F("{0} 分鐘", minutes);
        }

        public static string WindowShort(int minutes)
        {
            if (minutes <= 0) return "Q";
            if (minutes == 10080) return L.T("週");
            if (minutes == 1440) return L.T("日");
            if (minutes >= 40000 && minutes <= 46000) return L.T("月");
            if (minutes % 1440 == 0) return (minutes / 1440) + "d";
            if (minutes % 60 == 0) return (minutes / 60) + "h";
            if (minutes > 60 && minutes % 60 >= 55) return (minutes / 60 + 1) + "h";
            return minutes + "m";
        }

        public static string Title(string s)
        {
            if (string.IsNullOrEmpty(s)) return s;
            return char.ToUpperInvariant(s[0]) + s.Substring(1);
        }
    }
}
