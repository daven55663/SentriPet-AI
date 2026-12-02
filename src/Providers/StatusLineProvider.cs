using System;
using System.Linq;
using System.Text.RegularExpressions;

namespace SentriPet
{
    /// <summary>
    /// A pet for a catalog tool whose quota comes through its status line (#42; agy first): the buckets SentriPet saved the
    /// last time the tool ran its status line, and "working" while the tool writes to its activity folder.
    /// </summary>
    class StatusLineProvider : Provider
    {
        readonly CatalogEntry entry;
        readonly ActivityWatcher activity;

        public StatusLineProvider(CatalogEntry e)
        {
            entry = e;
            Id = e.Id;
            Name = e.Name;
            Mascot = e.Mascot ?? "antenna";
            Color = e.Color ?? Rgba.SlateGray;
            if (e.StatusLine.Activity != null) activity = new ActivityWatcher(AppPaths.Expand(e.StatusLine.Activity), "*");
        }

        public CatalogEntry Entry { get { return entry; } }

        public override int IntervalSeconds { get { return 20; } }

        public override Detection Detect()
        {
            var d = entry.Detect();
            d.UsageSupported = true;
            d.Hint = L.F("在設定的「AI 服務」打開「連接 {0} 狀態列」，就會顯示官方的剩餘額度", entry.Name);
            return d;
        }

        public override Snapshot Fetch(bool force, AppSettings settings)
        {
            if (activity != null) activity.Ensure();
            bool active = activity != null && activity.ActiveWithin(25);
            ToolBridge b;
            if (settings == null || !settings.ToolStatusLines.TryGetValue(Id, out b) || !b.On)
                return new Snapshot { Offline = true, Error = L.F("還沒連接 {0} 的狀態列", entry.Name) };
            var data = ToolStatusLine.Load(Id);
            if (data == null) return new Snapshot { Error = L.F("用一次 {0}，它的狀態列就會把額度交給 SentriPet", entry.Name), Active = active };
            var now = DateTime.UtcNow;
            var snap = new Snapshot
            {
                Source = Catalog.Localized(entry.StatusLine.Source) ?? L.F("{0} 狀態列", entry.Name),
                ObservedAt = data.At,
                Plan = data.Plan,
                Active = active,
                Stale = now - data.At > TimeSpan.FromHours(12),
            };
            foreach (var x in data.Buckets)
            {
                var m = new Meter
                {
                    Key = x.Key,
                    Label = ToolStatusLine.Describe(x.Key, x.Label),
                    ShortLabel = ToolStatusLine.WindowFromName(x.Key) > 0 ? ToolStatusLine.ShortFor(x.Key, x.WindowMinutes) : Short(x.Label),
                    Used = 100 - x.Remaining,
                    ResetsAt = x.ResetsAt,
                    WindowMinutes = x.WindowMinutes,
                };
                // past its reset: the quota is fresh again until the tool says otherwise
                if (m.ResetsAt.HasValue && m.ResetsAt.Value <= now) { m.Used = 0; m.WasReset = true; m.ResetsAt = null; }
                snap.Meters.Add(m);
            }
            if (snap.Meters.Count == 0) return new Snapshot { Error = L.F("{0} 的狀態列沒有帶額度資訊", entry.Name), Active = active, ObservedAt = data.At };
            snap.Note = L.F("數字在 {0} 每次更新狀態列時刷新", entry.Name);
            if (data.ResetCredits != null) snap.SetResetCredits(data.ResetCredits.WithoutExpired(now));   // (#44)
            return snap;
        }

        /// <summary>"Gemini 4 Pro" → "G4", "Flash" → "Fla".</summary>
        internal static string Short(string label)
        {
            var words = Regex.Split(label ?? "", @"[\s_\-()]+").Where(w => w.Length > 0).ToList();
            if (words.Count >= 2) return string.Concat(words.Take(2).Select(w => char.IsDigit(w[0]) ? w.Substring(0, 1) : char.ToUpperInvariant(w[0]).ToString()));
            string s = words.Count == 1 ? words[0] : "?";
            return s.Length > 3 ? s.Substring(0, 3) : s;
        }

        public override void Dispose()
        {
            if (activity != null) activity.Dispose();
        }
    }
}
