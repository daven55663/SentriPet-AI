using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;

namespace SentriPet
{
    /// <summary>
    /// How SentriPet reads a tool's quota through its own status-line command (like Claude Code's, #9): the tool's
    /// settings file gets <c>statusLine = { type: command, command: "SentriPet --statusline --tool &lt;id&gt;" }</c>
    /// (plus any extra keys), and the tool hands the status data — with its quota — to SentriPet (#42).
    /// </summary>
    class StatusLineRecipe
    {
        public string Settings;                 // "~/…/settings.json"
        public Dictionary<string, object> Extra = new Dictionary<string, object>();   // more keys for the statusLine object
        public string Activity;                 // a folder the tool writes to while it works (optional)
        public object Source;                   // what the hover card calls the source (text or one per language)
    }

    /// <summary>
    /// An AI tool SentriPet can recognise: by folders that exist, commands on the PATH, editor extensions or installed
    /// apps — nothing is run. With a status-line recipe it also gets a pet of its own (see <see cref="StatusLineProvider"/>).
    /// </summary>
    class CatalogEntry
    {
        public string Id;
        public object NameText;                 // a text, or one per language
        public object HintText;
        public Rgba? Color;
        public string Mascot;
        public string[] Paths = new string[0];
        public string[] Commands = new string[0];
        public string[] EditorExtensions = new string[0];
        public string[] MsixPackages = new string[0];
        public StatusLineRecipe StatusLine;

        public string Name { get { return Catalog.Localized(NameText) ?? Id; } }
        public string Hint { get { return Catalog.Localized(HintText); } }

        public Detection Detect()
        {
            var d = new Detection { UsageSupported = StatusLine != null };
            foreach (var p in Paths) if (AppPaths.Glob(p).Count > 0) { d.Evidence.Add(L.F("資料夾 {0}", AppPaths.ShortPath(AppPaths.Expand(p)))); break; }
            foreach (var c in Commands) if (AppPaths.Which(c) != null) { d.Evidence.Add(L.F("{0} 指令", c)); break; }
            foreach (var e in EditorExtensions) if (AppPaths.EditorExtensions(e).Count > 0) { d.Evidence.Add(L.T("編輯器擴充")); break; }
            foreach (var m in MsixPackages) if (AppPaths.MsixInstalled(m)) { d.Evidence.Add(L.T("已安裝 App")); break; }
            d.Installed = d.Evidence.Count > 0;
            d.Hint = Hint ?? L.T("目前沒有公開的用量來源，可在外掛資料夾放一個 JSON 設定檔接上");
            return d;
        }

        /// <summary>The entries in use (built in, updated from GitHub).</summary>
        public static List<CatalogEntry> All { get { return Catalog.Entries; } }
    }

    /// <summary>
    /// The list of AI tools SentriPet recognises (#42). It ships inside the program (src/Core/catalog.json) and, with the
    /// daily look for a new version, is refreshed from the same file on GitHub — so a tool that appears later is
    /// recognised without waiting for a release. The list is data only and every entry is checked: an id, names,
    /// a colour, folders to look for (under the home or program folders), command names to look up on the PATH, and
    /// optionally a status-line recipe whose settings file must be a .json file under the home folder.
    /// </summary>
    static class Catalog
    {
        public const int Format = 1;
        public const string RemoteUrl = "https://raw.githubusercontent.com/daven55663/SentriPet-AI/main/src/Core/catalog.json";
        static readonly string[] Mascots = { "sparkle", "prompt", "goggles", "llama", "antenna", "cat" };
        static readonly object gate = new object();
        static List<CatalogEntry> entries;

        /// <summary>The copy downloaded from GitHub.</summary>
        public static string CacheFile { get { return Path.Combine(AppPaths.DataDir, "catalog.json"); } }
        /// <summary>When the copy in use was published ("yyyy-MM-dd"), and where it came from.</summary>
        public static string Updated { get; private set; }
        public static bool FromGitHub { get; private set; }

        public static List<CatalogEntry> Entries
        {
            get
            {
                lock (gate)
                {
                    if (entries == null) Load();
                    return entries;
                }
            }
        }

        /// <summary>The built-in list, with the downloaded one on top when it is newer (by "updated").</summary>
        public static void Load()
        {
            lock (gate)
            {
                var problems = new List<string>();
                string updated;
                var built = Parse(Embedded(), problems, out updated) ?? new List<CatalogEntry>();
                Updated = updated;
                FromGitHub = false;
                try
                {
                    if (File.Exists(CacheFile))
                    {
                        string remoteUpdated;
                        var remote = Parse(File.ReadAllText(CacheFile, Encoding.UTF8), problems, out remoteUpdated);
                        if (remote != null && string.CompareOrdinal(remoteUpdated ?? "", updated ?? "") > 0)
                        {
                            built = Merge(built, remote);
                            Updated = remoteUpdated;
                            FromGitHub = true;
                        }
                    }
                }
                catch (Exception ex) { Log.Warn("catalog: " + ex.Message); }
                foreach (var p in problems) Log.Warn("catalog: " + p);
                entries = built;
            }
        }

        /// <summary>Entries of <paramref name="over"/> replace those with the same id; new ones are added.</summary>
        public static List<CatalogEntry> Merge(List<CatalogEntry> under, List<CatalogEntry> over)
        {
            var list = under.Where(e => !over.Any(o => o.Id == e.Id)).ToList();
            list.InsertRange(0, over);
            // keep the built-in order where it can
            return list.OrderBy(e => { int i = under.FindIndex(u => u.Id == e.Id); return i < 0 ? int.MaxValue : i; }).ToList();
        }

        static string Embedded()
        {
            using (var s = typeof(Catalog).Assembly.GetManifestResourceStream("SentriPet.catalog.json"))
            {
                if (s == null) return null;
                using (var r = new StreamReader(s, Encoding.UTF8)) return r.ReadToEnd();
            }
        }

        /// <summary>
        /// Downloads the list from GitHub (blocking); true when a newer one was saved. Only a GET of a public file — no
        /// data about the user is sent.
        /// </summary>
        public static bool Refresh(string url = null, int timeoutMs = 15000)
        {
            int status;
            string body = Net.Request("GET", url ?? RemoteUrl, new Dictionary<string, string> { { "Accept", "application/json" } }, null, timeoutMs, out status);
            if (status != 200) throw new UpdateException(L.F("GitHub 回應 HTTP {0}", status));
            var problems = new List<string>();
            string updated;
            var list = Parse(body, problems, out updated);
            if (list == null) throw new UpdateException(L.T("GitHub 的回應看不懂"));
            foreach (var p in problems) Log.Warn("catalog from GitHub: " + p);
            if (string.CompareOrdinal(updated ?? "", Updated ?? "") <= 0) return false;
            AppPaths.EnsureDataDirs();
            string tmp = CacheFile + ".tmp";
            File.WriteAllText(tmp, body, new UTF8Encoding(false));
            File.Move(tmp, CacheFile, true);
            Load();
            return true;
        }

        // ------------------------------------------------------------------ reading and checking

        static readonly Regex IdRx = new Regex(@"^[a-z0-9][a-z0-9-]{0,31}$");
        static readonly Regex CommandRx = new Regex(@"^[A-Za-z0-9._-]{1,40}$");
        static readonly Regex ExtensionRx = new Regex(@"^[a-z0-9-]+\.[a-z0-9-]+$");
        static readonly Regex PackageRx = new Regex(@"^[A-Za-z0-9.-]{1,80}$");
        static readonly string[] PathStarts = { "~/", "%APPDATA%/", "%LOCALAPPDATA%/", "%PROGRAMFILES%/", "%ProgramFiles%/", "/Applications/", "/opt/", "/usr/local/", "/usr/share/", "/usr/bin/" };

        /// <summary>The entries of a catalog.json; null when it is not one. Entries that break a rule are left out (listed in problems).</summary>
        public static List<CatalogEntry> Parse(string json, List<string> problems, out string updated)
        {
            updated = null;
            var o = Json.Obj(Json.TryParse(json ?? ""));
            if (o == null) return null;
            int format = (int)(Json.Num(Json.Get(o, "format")) ?? 0);
            if (format < 1 || format > Format) { problems.Add("format " + format + " is not supported"); return null; }
            updated = Json.Str(Json.Get(o, "updated"));
            if (updated == null || !Regex.IsMatch(updated, @"^\d{4}-\d{2}-\d{2}$")) { problems.Add("no valid \"updated\" date"); return null; }
            var list = new List<CatalogEntry>();
            var arr = Json.Arr(Json.Get(o, "entries"));
            if (arr == null) return null;
            foreach (var x in arr)
            {
                var e = Json.Obj(x);
                string why = null;
                var entry = e != null ? Entry(e, out why) : null;
                if (entry == null) { problems.Add("entry " + (Json.Str(Json.Get(e, "id")) ?? "?") + ": " + (e == null ? "not an object" : why)); continue; }
                string min = Json.Str(Json.Get(e, "minApp"));
                if (min != null && Updater.IsNewer(min, AppInfo.Version)) continue;   // for a newer SentriPet
                if (list.Any(y => y.Id == entry.Id)) { problems.Add("entry " + entry.Id + ": listed twice"); continue; }
                list.Add(entry);
            }
            return list;
        }

        static CatalogEntry Entry(Dictionary<string, object> e, out string why)
        {
            why = null;
            var c = new CatalogEntry { Id = Json.Str(Json.Get(e, "id")) };
            if (c.Id == null || !IdRx.IsMatch(c.Id)) { why = "bad id"; return null; }
            c.NameText = Json.Get(e, "name");
            if (!TextOk(c.NameText, 40)) { why = "bad name"; return null; }
            c.HintText = Json.Get(e, "hint");
            if (c.HintText != null && !TextOk(c.HintText, 200)) { why = "bad hint"; return null; }
            string color = Json.Str(Json.Get(e, "color"));
            if (color != null)
            {
                if (!Regex.IsMatch(color, "^#[0-9A-Fa-f]{6}$")) { why = "bad color"; return null; }
                c.Color = Rgba.Hex(color);
            }
            c.Mascot = Json.Str(Json.Get(e, "mascot"));
            if (c.Mascot != null && Array.IndexOf(Mascots, c.Mascot) < 0) { why = "bad mascot"; return null; }
            c.Paths = Strings(Json.Get(e, "paths"), PathOk, ref why, "paths");
            c.Commands = Strings(Json.Get(e, "commands"), s => CommandRx.IsMatch(s), ref why, "commands");
            c.EditorExtensions = Strings(Json.Get(e, "editorExtensions"), s => ExtensionRx.IsMatch(s), ref why, "editorExtensions");
            c.MsixPackages = Strings(Json.Get(e, "msixPackages"), s => PackageRx.IsMatch(s), ref why, "msixPackages");
            if (why != null) return null;
            if (c.Paths.Length + c.Commands.Length + c.EditorExtensions.Length + c.MsixPackages.Length == 0) { why = "nothing to detect it by"; return null; }
            var sl = Json.Obj(Json.Get(e, "statusLine"));
            if (sl != null)
            {
                var r = new StatusLineRecipe { Settings = Json.Str(Json.Get(sl, "settings")), Activity = Json.Str(Json.Get(sl, "activity")), Source = Json.Get(sl, "source") };
                if (r.Settings == null || !r.Settings.StartsWith("~/") || !r.Settings.EndsWith(".json", StringComparison.OrdinalIgnoreCase) || r.Settings.Contains(".."))
                { why = "statusLine.settings must be a .json file under ~/"; return null; }
                if (r.Activity != null && (!r.Activity.StartsWith("~/") || r.Activity.Contains(".."))) { why = "statusLine.activity must be under ~/"; return null; }
                if (r.Source != null && !TextOk(r.Source, 40)) { why = "bad statusLine.source"; return null; }
                var extra = Json.Obj(Json.Get(sl, "extra"));
                if (extra != null)
                    foreach (var kv in extra)
                    {
                        // plain options only (booleans, numbers, short texts), never the command itself
                        if (kv.Key == "command" || kv.Key == "type" || !Regex.IsMatch(kv.Key, "^[A-Za-z_]{1,40}$")) { why = "bad statusLine.extra key " + kv.Key; return null; }
                        if (!(kv.Value is bool || Json.Num(kv.Value).HasValue || (kv.Value is string && ((string)kv.Value).Length <= 40))) { why = "bad statusLine.extra value"; return null; }
                        r.Extra[kv.Key] = kv.Value;
                    }
                c.StatusLine = r;
            }
            return c;
        }

        static bool PathOk(string p)
        {
            return p.Length <= 200 && !p.Contains("..") && PathStarts.Any(s => p.StartsWith(s, StringComparison.Ordinal));
        }

        static string[] Strings(object o, Func<string, bool> ok, ref string why, string what)
        {
            var arr = Json.Arr(o);
            if (arr == null) return new string[0];
            var list = new List<string>();
            foreach (var x in arr)
            {
                var s = Json.Str(x);
                if (s == null || !ok(s)) { if (why == null) why = "bad " + what + " value " + (s ?? "?"); continue; }
                list.Add(s);
            }
            return list.Take(8).ToArray();
        }

        static bool TextOk(object o, int max)
        {
            var s = o as string;
            if (s != null) return s.Trim().Length > 0 && s.Length <= max;
            var d = Json.Obj(o);
            return d != null && d.Count > 0 && d.Values.All(v => v is string && ((string)v).Length <= max);
        }

        /// <summary>A text, or the one for the language in use (then the other Chinese, then English).</summary>
        public static string Localized(object o)
        {
            var s = o as string;
            if (s != null) return s;
            var d = Json.Obj(o);
            if (d == null || d.Count == 0) return null;
            object x;
            if (d.TryGetValue(L.Current, out x) && x is string) return (string)x;
            if (L.Current.StartsWith("zh") && d.TryGetValue(L.Current == "zh-TW" ? "zh-CN" : "zh-TW", out x) && x is string) return (string)x;
            if (d.TryGetValue("en", out x) && x is string) return (string)x;
            return d.Values.OfType<string>().FirstOrDefault();
        }
    }
}
