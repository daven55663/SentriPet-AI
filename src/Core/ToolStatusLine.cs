using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace SentriPet
{
    /// <summary>A tool's status line connected to SentriPet (#42): on, and the user's own status line it replaced.</summary>
    class ToolBridge
    {
        public bool On;
        public string Chain;   // the statusLine object the user had (JSON), still shown and put back when turned off
    }

    /// <summary>
    /// Status lines of other AI tools (#42), the way <see cref="ClaudeStatusLine"/> works for Claude Code: a tool from the
    /// catalog with a status-line recipe (agy, the Antigravity CLI, first) runs <c>SentriPet --statusline --tool &lt;id&gt;</c>
    /// and hands it its status data. SentriPet keeps only the quota numbers it finds in it — each bucket's remaining share
    /// and reset time — and the names of the fields (no values) to understand new formats; nothing else of the input is
    /// saved. Connect/Disconnect edit the tool's settings file (with a backup), keeping the user's own status line.
    /// </summary>
    static class ToolStatusLine
    {
        public class Bucket
        {
            public string Key, Label;
            public double Remaining;       // 0..100
            public DateTime? ResetsAt;     // UTC
            public int WindowMinutes;
        }

        public class Data
        {
            public DateTime At;            // UTC
            public string Plan;
            public List<Bucket> Buckets = new List<Bucket>();
            public List<string> Shape = new List<string>();   // the input's field paths and types, no values
            public ResetCreditInfo ResetCredits;               // (#44) when the tool mentions any
        }

        internal static string DirOverride, HomeOverride;
        static string Home { get { return HomeOverride ?? AppPaths.Home; } }

        public static string DataFile(string id) { return Path.Combine(DirOverride ?? Path.Combine(AppPaths.DataDir, "statusline"), id + ".json"); }

        /// <summary>The tool's settings file named by its recipe ("~/…").</summary>
        public static string SettingsFile(StatusLineRecipe r) { return Path.Combine(Home, r.Settings.Substring(2).Replace('/', Path.DirectorySeparatorChar)); }

        // ------------------------------------------------------------------ the command the tool runs

        public static int Run(string id, TextReader stdin, TextWriter stdout, AppSettings s, DateTime nowUtc)
        {
            string input = stdin.ReadToEnd();
            Data d = null;
            var root = Json.TryParse(input ?? "");
            if (root != null && Regex.IsMatch(id ?? "", "^[a-z0-9][a-z0-9-]{0,31}$"))
            {
                d = Extract(root, nowUtc);
                try { Save(id, d); } catch (Exception ex) { Log.Warn("status line " + id + ": " + ex.Message); }
            }
            ToolBridge b;
            string chained = null;
            if (s != null && s.ToolStatusLines.TryGetValue(id ?? "", out b) && !string.IsNullOrEmpty(b.Chain))
            {
                string cmd = Json.Str(Json.Get(Json.TryParse(b.Chain), "command"));
                if (!string.IsNullOrEmpty(cmd) && !IsOurs(cmd)) chained = RunChained(cmd, input);
            }
            stdout.Write(chained ?? OwnLine(d));
            stdout.Flush();
            return 0;
        }

        /// <summary>A short line of our own (the tool's default status line usually stays as well).</summary>
        internal static string OwnLine(Data d)
        {
            if (d == null || d.Buckets.Count == 0) return AppInfo.Name;
            return AppInfo.Name + " · " + string.Join(" · ", d.Buckets.Take(2).Select(b => Describe(b.Key, b.Label) + " " + Fmt.Pct(b.Remaining)));
        }

        /// <summary>The user's own status line, run like the tool runs commands (cmd.exe on Windows, sh elsewhere).</summary>
        internal static string RunChained(string command, string input)
        {
            try
            {
                var psi = new ProcessStartInfo { UseShellExecute = false, RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true, StandardOutputEncoding = Encoding.UTF8 };
                if (Os.Windows) { psi.FileName = Environment.GetEnvironmentVariable("ComSpec") ?? "cmd.exe"; psi.Arguments = "/d /s /c \"" + command + "\""; }
                else { psi.FileName = "/bin/sh"; psi.ArgumentList.Add("-c"); psi.ArgumentList.Add(command); }
                using (var p = Process.Start(psi))
                {
                    p.StandardError.ReadToEndAsync();
                    try
                    {
                        var w = new StreamWriter(p.StandardInput.BaseStream, new UTF8Encoding(false));
                        w.Write(input);
                        w.Close();
                    }
                    catch (IOException) { }
                    var output = p.StandardOutput.ReadToEndAsync();
                    if (!p.WaitForExit(10000)) { try { p.Kill(true); } catch { } return null; }
                    return output.Result;
                }
            }
            catch (Exception ex) { Log.Warn("chained status line: " + ex.Message); return null; }
        }

        // ------------------------------------------------------------------ finding the quota in the input

        static readonly string[] FractionKeys = { "remaining_fraction", "remainingFraction" };
        static readonly string[] RemainingPctKeys = { "remaining_percent", "remaining_percentage", "percent_remaining", "remainingPercent" };
        static readonly string[] UsedPctKeys = { "used_percentage", "used_percent", "usedPercent", "usage_percent", "utilization" };
        static readonly string[] ResetKeys = { "reset_time", "resetTime", "resets_at", "resetsAt", "reset_at", "resetAt", "quota_reset_time" };
        static readonly string[] ResetInKeys = { "reset_in_seconds", "resetInSeconds", "resets_in_seconds" };
        static readonly string[] LabelKeys = { "label", "display_name", "displayName", "model_display_name", "name", "model_name", "model", "bucket", "bucket_id", "id" };
        static readonly string[] PlanKeys = { "plan_tier", "plan", "plan_name", "tier", "subscription" };
        static readonly Dictionary<string, int> WindowWords = new Dictionary<string, int>
        {
            { "5h", 300 }, { "5hr", 300 }, { "daily", 1440 }, { "day", 1440 }, { "weekly", 10080 }, { "week", 10080 }, { "monthly", 43200 }, { "month", 43200 },
        };

        /// <summary>Quota buckets anywhere in the input: objects with a remaining share (or a used percentage under a quota-like key).</summary>
        internal static Data Extract(object root, DateTime nowUtc)
        {
            var d = new Data { At = nowUtc };
            var shape = new SortedSet<string>(StringComparer.Ordinal);
            Walk(root, "", null, d, shape, nowUtc, 0);
            d.Shape = shape.Take(300).ToList();
            // one per name, in a fixed order (tools may send them in any order; the big number must stay on the same quota):
            // the tool's own models first, third-party ones last, then by name, the shorter window first
            d.Buckets = d.Buckets.GroupBy(b => b.Key).Select(g => g.OrderBy(b => b.Remaining).First())
                .OrderBy(b => ThirdParty(b.Key) ? 1 : 0).ThenBy(b => Group(b.Key), StringComparer.Ordinal)
                .ThenBy(b => b.WindowMinutes > 0 ? b.WindowMinutes : int.MaxValue).ThenBy(b => b.Key, StringComparer.Ordinal).Take(6).ToList();
            var top = Json.Obj(root);
            if (top != null) foreach (var k in PlanKeys) { var p = Json.Str(Json.Get(top, k)); if (!string.IsNullOrEmpty(p) && p.Length <= 30) { d.Plan = p; break; } }
            d.ResetCredits = ResetCreditInfo.Find(root, nowUtc);
            return d;
        }

        static void Walk(object node, string path, string parentKey, Data d, SortedSet<string> shape, DateTime now, int depth)
        {
            if (node == null || depth > 12) return;
            var o = Json.Obj(node);
            if (o != null)
            {
                var b = BucketOf(o, path, parentKey, now);
                if (b != null) d.Buckets.Add(b);
                foreach (var kv in o)
                {
                    string p = path.Length == 0 ? kv.Key : path + "." + kv.Key;
                    shape.Add(p + ":" + TypeOf(kv.Value));
                    Walk(kv.Value, p, kv.Key, d, shape, now, depth + 1);
                }
                return;
            }
            var arr = Json.Arr(node);
            if (arr != null) foreach (var x in arr) Walk(x, path + "[]", parentKey, d, shape, now, depth + 1);
        }

        static string TypeOf(object v)
        {
            if (v == null) return "null";
            if (v is string) return "text";
            if (v is bool) return "bool";
            if (Json.Num(v).HasValue) return "number";
            if (Json.Obj(v) != null) return "object";
            if (Json.Arr(v) != null) return "list";
            return "?";
        }

        static object First(Dictionary<string, object> o, string[] keys)
        {
            foreach (var k in keys) { object v; if (o.TryGetValue(k, out v) && v != null) return v; }
            return null;
        }

        static Bucket BucketOf(Dictionary<string, object> o, string path, string parentKey, DateTime now)
        {
            string lower = path.ToLowerInvariant();
            if (lower.Contains("context") || lower.Contains("cost")) return null;   // the context window, money — not a quota
            double? remaining = null;
            var frac = Json.Num(First(o, FractionKeys));
            if (frac.HasValue) remaining = frac.Value <= 1.0001 ? frac.Value * 100 : frac.Value;
            if (!remaining.HasValue) remaining = Json.Num(First(o, RemainingPctKeys));
            if (!remaining.HasValue && Regex.IsMatch(lower, "quota|rate|limit|bucket"))
            {
                var used = Json.Num(First(o, UsedPctKeys));
                if (used.HasValue) remaining = 100 - used.Value;
            }
            if (!remaining.HasValue) return null;
            var b = new Bucket { Remaining = Math.Max(0, Math.Min(100, remaining.Value)) };
            b.ResetsAt = Json.Date(First(o, ResetKeys));
            if (b.ResetsAt.HasValue && b.ResetsAt.Value.Year < 2001) b.ResetsAt = null;   // 1970: the window has not started (unused)
            var resetIn = Json.Num(First(o, ResetInKeys));
            if (!b.ResetsAt.HasValue && resetIn.HasValue && resetIn.Value > 0) b.ResetsAt = now.AddSeconds(resetIn.Value);
            var window = Json.Num(First(o, new[] { "window_minutes", "windowMinutes" }));
            var windowSec = Json.Num(First(o, new[] { "window_seconds", "windowSeconds" }));
            string label = null;
            foreach (var k in LabelKeys) { var s = Json.Str(Json.Get(o, k)); if (!string.IsNullOrWhiteSpace(s) && s.Length <= 60) { label = s.Trim(); break; } }
            if (label == null && parentKey != null && !Regex.IsMatch(parentKey, @"^\d+$")) label = parentKey;
            label = label ?? "quota";
            b.Key = Regex.Replace(label.ToLowerInvariant(), "[^a-z0-9]+", "-").Trim('-');
            if (b.Key.Length == 0) b.Key = "quota";
            b.Label = Pretty(label);
            if (window.HasValue) b.WindowMinutes = (int)window.Value;
            else if (windowSec.HasValue) b.WindowMinutes = (int)(windowSec.Value / 60);
            else if (WindowFromName(b.Key) > 0) b.WindowMinutes = WindowFromName(b.Key);
            else if (b.ResetsAt.HasValue && b.ResetsAt.Value > now) b.WindowMinutes = GuessWindow(b.ResetsAt.Value - now);
            return b;
        }

        static bool ThirdParty(string key) { var w = (key ?? "").Split('-'); return w.Contains("3p") || w.Contains("thirdparty") || w.Contains("third"); }

        /// <summary>The name without its window words: "gemini-5h" → "gemini".</summary>
        static string Group(string key) { return string.Join("-", (key ?? "").Split('-').Where(w => !WindowWords.ContainsKey(w))); }

        /// <summary>"gemini-5h" → 300, "3p-weekly" → 10080; 0 when the name says nothing about the window.</summary>
        internal static int WindowFromName(string key)
        {
            foreach (var w in (key ?? "").ToLowerInvariant().Split('-', '_', ' '))
            {
                int m;
                if (WindowWords.TryGetValue(w, out m)) return m;
            }
            return 0;
        }

        /// <summary>
        /// A bucket's name in the language in use: "gemini-5h" → "Gemini 5 小時", "3p-weekly" → "第三方模型 每週"; names
        /// without a window word stay as the tool wrote them.
        /// </summary>
        internal static string Describe(string key, string label)
        {
            var words = (key ?? "").Split('-');
            int window = WindowFromName(key);
            if (window == 0) return label ?? key;
            var parts = new List<string>();
            foreach (var w in words)
            {
                if (WindowWords.ContainsKey(w)) continue;
                parts.Add(w == "3p" ? L.T("第三方模型") : w.Length > 0 ? char.ToUpperInvariant(w[0]) + w.Substring(1) : w);
            }
            parts.Add(window == 300 ? L.T("5 小時") : window == 1440 ? L.T("每日") : window == 10080 ? L.T("每週") : L.T("每月"));
            return L.Finish(string.Join(" ", parts.Where(x => x.Length > 0)));
        }

        /// <summary>A short name for small plates: "G5h", "G週", "3P5h".</summary>
        internal static string ShortFor(string key, int windowMinutes)
        {
            var words = (key ?? "").Split('-').Where(w => w.Length > 0 && !WindowWords.ContainsKey(w)).ToList();
            string prefix = words.Count == 0 ? "" : words[0] == "3p" ? "3P" : char.ToUpperInvariant(words[0][0]).ToString();
            return L.Finish(prefix + Fmt.WindowShort(windowMinutes));
        }

        /// <summary>The window a reset this far away most likely belongs to: 5 hours, a day, a week or a month.</summary>
        internal static int GuessWindow(TimeSpan left)
        {
            if (left <= TimeSpan.FromHours(5.05)) return 300;
            if (left <= TimeSpan.FromHours(24.1)) return 1440;
            if (left <= TimeSpan.FromDays(7.05)) return 10080;
            return 43200;
        }

        static string Pretty(string s)
        {
            if (Regex.IsMatch(s, "^[a-z0-9_-]+$")) s = string.Join(" ", s.Split(new[] { '_', '-' }, StringSplitOptions.RemoveEmptyEntries).Select(w => w.Length > 0 ? char.ToUpperInvariant(w[0]) + w.Substring(1) : w));
            return s.Length > 24 ? s.Substring(0, 23) + "…" : s;
        }

        // ------------------------------------------------------------------ the saved numbers

        public static void Save(string id, Data d, string path = null)
        {
            path = path ?? DataFile(id);
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            var o = new Dictionary<string, object>
            {
                { "version", 1 },
                { "at", d.At.ToString("o", System.Globalization.CultureInfo.InvariantCulture) },
                { "plan", d.Plan },
                { "buckets", d.Buckets.Select(b => (object)new Dictionary<string, object>
                    {
                        { "key", b.Key }, { "label", b.Label }, { "remaining", Math.Round(b.Remaining, 2) }, { "windowMinutes", b.WindowMinutes },
                        { "resetsAt", b.ResetsAt.HasValue ? b.ResetsAt.Value.ToString("o", System.Globalization.CultureInfo.InvariantCulture) : null },
                    }).ToList() },
                { "shape", d.Shape.Cast<object>().ToList() },
                { "resetCredits", d.ResetCredits != null ? d.ResetCredits.ToJson() : null },
            };
            string tmp = path + "." + Process.GetCurrentProcess().Id + ".tmp";
            File.WriteAllText(tmp, Json.Serialize(o, true), new UTF8Encoding(false));
            File.Move(tmp, path, true);
        }

        public static Data Load(string id, string path = null)
        {
            path = path ?? DataFile(id);
            try
            {
                if (!File.Exists(path)) return null;
                var o = Json.Obj(Json.TryParse(AppPaths.ReadShared(path)));
                if (o == null) return null;
                var d = new Data { At = Json.Date(Json.Get(o, "at")) ?? File.GetLastWriteTimeUtc(path), Plan = Json.Str(Json.Get(o, "plan")) };
                d.ResetCredits = ResetCreditInfo.FromJson(Json.Get(o, "resetCredits"));
                var arr = Json.Arr(Json.Get(o, "buckets"));
                if (arr != null)
                    foreach (var x in arr)
                    {
                        var b = Json.Obj(x);
                        var rem = Json.Num(Json.Get(b, "remaining"));
                        if (b == null || !rem.HasValue) continue;
                        d.Buckets.Add(new Bucket
                        {
                            Key = Json.Str(Json.Get(b, "key")) ?? "quota",
                            Label = Json.Str(Json.Get(b, "label")) ?? "quota",
                            Remaining = Math.Max(0, Math.Min(100, rem.Value)),
                            ResetsAt = Json.Date(Json.Get(b, "resetsAt")),
                            WindowMinutes = (int)(Json.Num(Json.Get(b, "windowMinutes")) ?? 0),
                        });
                    }
                var shape = Json.Arr(Json.Get(o, "shape"));
                if (shape != null) d.Shape = shape.Cast<object>().Select(x => Json.Str(x)).Where(x => x != null).ToList();
                return d;
            }
            catch (Exception ex) { Log.Warn("status line data " + id + ": " + ex.Message); return null; }
        }

        // ------------------------------------------------------------------ turning it on and off

        /// <summary>How the tool should start us (it runs the command through cmd.exe on Windows, sh elsewhere).</summary>
        internal static string CommandFor(string exe, string id)
        {
            string p = exe.Contains(" ") ? (Os.Windows ? "\"" + exe + "\"" : "'" + exe.Replace("'", "'\\''") + "'") : exe;
            return p + " --statusline --tool " + id;
        }

        internal static bool IsOurs(string command)
        {
            return command != null && command.Contains("--statusline") && command.Contains("--tool") && command.IndexOf(AppInfo.Name, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        /// <summary>The tool's settings (empty when there is none); an exception when they cannot be read — then they are left alone.</summary>
        static Dictionary<string, object> ReadSettings(CatalogEntry e)
        {
            string path = SettingsFile(e.StatusLine);
            if (!File.Exists(path)) return new Dictionary<string, object>();
            string text = File.ReadAllText(path, Encoding.UTF8).TrimStart('﻿');
            if (string.IsNullOrWhiteSpace(text)) return new Dictionary<string, object>();
            var o = Json.Obj(Json.TryParse(text));
            if (o == null) throw new InvalidDataException(L.F("{0} 的設定檔格式看不懂，沒有修改", e.Name));
            return o;
        }

        /// <summary>Is SentriPet the status-line command in the tool's settings right now?</summary>
        public static bool IsConnected(CatalogEntry e)
        {
            try { return IsOurs(Json.Str(Json.Get(Json.Get(ReadSettings(e), "statusLine"), "command"))); }
            catch { return false; }
        }

        public static void Connect(AppSettings s, CatalogEntry e, string exe)
        {
            var root = ReadSettings(e);
            var existing = Json.Obj(Json.Get(root, "statusLine"));
            ToolBridge b;
            if (!s.ToolStatusLines.TryGetValue(e.Id, out b)) s.ToolStatusLines[e.Id] = b = new ToolBridge();
            if (existing != null && !IsOurs(Json.Str(Json.Get(existing, "command")))) b.Chain = Json.Serialize(existing, false);
            else if (existing == null) b.Chain = null;
            var line = new Dictionary<string, object>();
            if (existing != null) foreach (var kv in existing) line[kv.Key] = kv.Value;
            foreach (var kv in e.StatusLine.Extra) line[kv.Key] = kv.Value;
            line["type"] = "command";
            line["command"] = CommandFor(exe, e.Id);
            root["statusLine"] = line;
            ClaudeStatusLine.WriteClaudeSettings(SettingsFile(e.StatusLine), root);
            b.On = true;
        }

        /// <summary>Puts back the user's own status line (or none).</summary>
        public static void Disconnect(AppSettings s, CatalogEntry e)
        {
            ToolBridge b;
            s.ToolStatusLines.TryGetValue(e.Id, out b);
            var root = ReadSettings(e);
            if (IsOurs(Json.Str(Json.Get(Json.Get(root, "statusLine"), "command"))))
            {
                var original = b == null || string.IsNullOrEmpty(b.Chain) ? null : Json.Obj(Json.TryParse(b.Chain));
                if (original != null) root["statusLine"] = original;
                else root.Remove("statusLine");
                ClaudeStatusLine.WriteClaudeSettings(SettingsFile(e.StatusLine), root);
            }
            s.ToolStatusLines.Remove(e.Id);
        }

        /// <summary>At start: follows the program when it moved, and notices when the user removed the status line in the tool.</summary>
        public static void Repair(AppSettings s, string exe)
        {
            foreach (var id in s.ToolStatusLines.Where(kv => kv.Value.On).Select(kv => kv.Key).ToList())
            {
                var e = Catalog.Entries.FirstOrDefault(c => c.Id == id && c.StatusLine != null);
                if (e == null) continue;   // (not in this version's list)
                try
                {
                    string cmd = Json.Str(Json.Get(Json.Get(ReadSettings(e), "statusLine"), "command"));
                    if (!IsOurs(cmd)) { s.ToolStatusLines.Remove(id); Log.Info("status line bridge was removed in " + id + "'s settings"); continue; }
                    if (cmd != CommandFor(exe, id)) { Connect(s, e, exe); Log.Info("status line bridge " + id + " -> " + CommandFor(exe, id)); }
                }
                catch (Exception ex) { Log.Warn("status line bridge " + id + ": " + ex.Message); }
            }
        }
    }
}
