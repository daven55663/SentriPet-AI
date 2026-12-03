using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace SentriPet
{
    /// <summary>Claude: the transcript reader, the desktop history and the live estimate — all on sample files.</summary>
    static class ClaudeTests
    {
        static DateTime WholeSecond(DateTime t) { return new DateTime(t.Year, t.Month, t.Day, t.Hour, t.Minute, t.Second, DateTimeKind.Utc); }
        static DateTime Minute(DateTime t) { return new DateTime(t.Year, t.Month, t.Day, t.Hour, t.Minute, 0, DateTimeKind.Utc); }
        static DateTime TenMinutes(DateTime t) { return new DateTime(t.Year, t.Month, t.Day, t.Hour, t.Minute / 10 * 10, 0, DateTimeKind.Utc); }

        /// <summary>One assistant line as Claude Code writes it (only what the reader looks at, plus some content).</summary>
        internal static string Reply(string id, string req, DateTime at, string model, int input, int output, int cacheWrite, int cacheRead, string text)
        {
            var sb = new StringBuilder();
            sb.Append("{\"parentUuid\":\"p\",\"isSidechain\":false,\"type\":\"assistant\",\"timestamp\":\"").Append(TestKit.Iso(at)).Append('"');
            if (req != null) sb.Append(",\"requestId\":\"").Append(req).Append('"');
            sb.Append(",\"message\":{");
            if (id != null) sb.Append("\"id\":\"").Append(id).Append("\",");
            sb.Append("\"model\":\"").Append(model).Append("\",\"role\":\"assistant\",\"content\":[{\"type\":\"text\",\"text\":\"").Append(text ?? "ok").Append("\"}],");
            sb.Append("\"usage\":{\"input_tokens\":").Append(input).Append(",\"output_tokens\":").Append(output)
              .Append(",\"cache_creation_input_tokens\":").Append(cacheWrite).Append(",\"cache_read_input_tokens\":").Append(cacheRead)
              .Append(",\"service_tier\":\"standard\"}}}");
            return sb.ToString();
        }

        static Dictionary<string, object> Sample(DateTime t, string org, double? fh, double? sd)
        {
            var u = new Dictionary<string, object>();
            if (fh.HasValue) u["fh"] = fh.Value;
            if (sd.HasValue) u["sd"] = sd.Value;
            var o = new Dictionary<string, object> { { "t", Json.ToUnixMs(t) }, { "u", u } };
            if (org != null) o["org"] = org;
            return o;
        }

        static void WriteHistory(string path, List<Dictionary<string, object>> samples)
        {
            TestKit.WriteFile(path, Json.Serialize(new Dictionary<string, object> { { "samples", samples } }, false));
        }

        static void WriteLines(string path, IEnumerable<string> lines)
        {
            TestKit.WriteFile(path, string.Join("\n", lines) + "\n");
        }

        public static void Run(TestKit t)
        {
            string oldConfig = Environment.GetEnvironmentVariable("CLAUDE_CONFIG_DIR");
            try
            {
                Transcripts(t);
                HistoryLocation(t);
                History(t);
                Rate(t);
                Estimate(t);
                Accuracy(t);
                TwoAccounts(t);
            }
            finally
            {
                Environment.SetEnvironmentVariable("CLAUDE_CONFIG_DIR", oldConfig);
                ClaudeProvider.HistoryOverride = null;
                ClaudeStatusLine.FileOverride = null;
            }
        }

        /// <summary>
        /// Where the Store (MSIX) desktop app keeps plan-usage-history.json: older versions in the package's LocalCache,
        /// newer ones (5.1231) in %LOCALAPPDATA%\Claude-Data\claude_&lt;publisher id&gt;. Both are found; the newest file is read.
        /// </summary>
        static void HistoryLocation(TestKit t)
        {
            t.Section("Claude 桌面版用量紀錄的位置");
            t.Run("History location", () =>
            {
                if (!Os.Windows) { t.Skip("桌面版（MSIX）的資料夾", "只有 Windows 的商店版會搬資料夾"); return; }
                string old = Environment.GetEnvironmentVariable("LOCALAPPDATA");
                try
                {
                    string local = t.TempDir("claude-local");
                    Environment.SetEnvironmentVariable("LOCALAPPDATA", local);
                    ClaudeProvider.HistoryOverride = null;
                    string cache = Path.Combine(local, "Packages", "Claude_pzs8sxrjxfjjc", "LocalCache", "Roaming", "Claude", "plan-usage-history.json");
                    string moved = Path.Combine(local, "Claude-Data", "claude_pzs8sxrjxfjjc", "plan-usage-history.json");
                    var now = DateTime.UtcNow;
                    WriteHistory(cache, new List<Dictionary<string, object>> { Sample(now.AddDays(-1), "org", 5, 50) });
                    File.SetLastWriteTimeUtc(cache, now.AddDays(-1));
                    t.Equal("舊版：套件的 LocalCache", cache, ClaudeProvider.FindHistory());

                    WriteHistory(moved, new List<Dictionary<string, object>> { Sample(now, "org", 20, 97) });
                    File.SetLastWriteTimeUtc(moved, now.AddMinutes(1));
                    var all = ClaudeProvider.HistoryCandidates().ToList();
                    t.Check("新版：Claude-Data 也會找", all.Contains(moved) && all.Contains(cache), string.Join(" | ", all));
                    t.Equal("兩份都在時讀比較新的那份", moved, ClaudeProvider.FindHistory());
                }
                finally { Environment.SetEnvironmentVariable("LOCALAPPDATA", old); }
            });
        }

        /// <summary>A reply line as Claude Code writes it, saying where the session runs (#36).</summary>
        static string From(string entrypoint, string reply)
        {
            return "{\"entrypoint\":\"" + entrypoint + "\"," + reply.Substring(1);
        }

        /// <summary>
        /// The desktop app and the terminal signed in to different accounts, both writing to ~/.claude (#36): the desktop
        /// app's pet counts only its own sessions and leaves the status line alone; the "Claude CLI" pet shows the status line.
        /// </summary>
        static void TwoAccounts(TestKit t)
        {
            t.Section("桌面版和終端機是不同的 Claude 帳號（#36）");
            t.Run("Two accounts", () =>
            {
                var now = WholeSecond(DateTime.UtcNow);
                string root = t.TempDir("claude-two");
                Environment.SetEnvironmentVariable("CLAUDE_CONFIG_DIR", root);
                string history = Path.Combine(root, "plan-usage-history.json");
                ClaudeProvider.HistoryOverride = history;
                ClaudeStatusLine.FileOverride = Path.Combine(root, "sentripet-status.json");
                TestKit.WriteFile(ClaudeProvider.CalibrationFile, "{ \"fh\": { \"k\": 1e-5, \"at\": \"2026-10-01T06:00:00Z\" }, \"sd\": { \"k\": 1e-6, \"at\": \"2026-10-01T06:00:00Z\" } }");
                ClaudeProvider.ForgetCalibration();

                // the desktop app's account: 10% at its last sample, then 100k tokens in its Code tab
                WriteHistory(history, new List<Dictionary<string, object>> { Sample(now.AddHours(-2), null, 10, 20) });
                string desk = Path.Combine(root, "projects", "D--home", "desk.jsonl");
                WriteLines(desk, new[] { From("claude-desktop", Reply("msg_d0", "req_d0", now.AddHours(-1), "claude-opus-4-5", 100000, 0, 0, 0, null)) });
                // the terminal's account: 300k tokens from claude and the SDK, and its own official numbers
                string term = Path.Combine(root, "projects", "D--work", "cli.jsonl");
                WriteLines(term, new[]
                {
                    From("cli", Reply("msg_c0", "req_c0", now.AddMinutes(-50), "claude-opus-4-5", 200000, 0, 0, 0, null)),
                    From("sdk-cli", Reply("msg_c1", "req_c1", now.AddMinutes(-40), "claude-opus-4-5", 100000, 0, 0, 0, null)),
                });
                ClaudeStatusLine.Save(new ClaudeStatusLine.Data
                {
                    ObservedAt = now.AddMinutes(-5),
                    FiveHour = new ClaudeStatusLine.Window { Used = 50, ResetsAt = now.AddHours(3) },
                    SevenDay = new ClaudeStatusLine.Window { Used = 70, ResetsAt = now.AddDays(2) },
                });
                File.SetLastWriteTimeUtc(desk, now.AddSeconds(-20));
                File.SetLastWriteTimeUtc(term, now.AddMinutes(-10));

                var all = new ClaudeCodeUsage();
                all.Update();
                t.Near("沒分開：兩個帳號的 token 都算", 400000, all.Sum(now.AddDays(-1), now), 1);
                all.Only = ClaudeCodeUsage.Origin.Desktop;
                t.Near("只算桌面版：entrypoint claude-desktop", 100000, all.Sum(now.AddDays(-1), now), 1);
                t.Check("桌面版剛寫過對話紀錄：工作中", all.ActiveWithin(90));
                all.Only = ClaudeCodeUsage.Origin.Others;
                t.Near("其他（終端機 cli、SDK sdk-cli）", 300000, all.Sum(now.AddDays(-1), now), 1);
                t.Check("終端機 10 分鐘沒寫：沒在工作", !all.ActiveWithin(90));

                var split = new AppSettings { ClaudeStatusBridge = true, ClaudeCliSeparate = true };
                var desktopPet = new ClaudeProvider().Fetch(false, split).Meters.First(m => m.Key == "fh");
                t.Near("分開後的桌面版：10% + 自己的 10 萬 token ≈ 11%，不套用終端機的狀態列", 11, desktopPet.Used, 0.01);
                var cli = ClaudeProvider.ForCli();
                var cs = cli.Fetch(false, split);
                var cfh = cs.Meters.FirstOrDefault(m => m.Key == "fh");
                t.Check("Claude CLI：終端機帳號的官方數字", cli.Id == ClaudeProvider.CliId && cs.Error == null && cfh != null && cfh.Used == 50 && !cfh.ResetApprox && cs.Source.Contains("狀態列"),
                        cs.Error ?? cs.Source);
                // the status line is drawn again and again with the numbers of the session's last reply: they are dated by it
                var dated = ClaudeStatusLine.Extract(Json.Parse("{\"rate_limits\":{\"five_hour\":{\"used_percentage\":0,\"resets_at\":" + TestKit.Unix(now.AddHours(2)) +
                                                                "}},\"transcript_path\":" + Json.Serialize(term, false) + "}"), now);
                t.Equal("狀態列的數字是那個對話最後一次回覆時的", now.AddMinutes(-40), dated.ObservedAt);

                // between two readings: the terminal's replies since, at first with the desktop app's ratio…
                File.Delete(ClaudeStatusLine.FileOverride);
                ClaudeStatusLine.Save(new ClaudeStatusLine.Data { ObservedAt = now.AddMinutes(-60), FiveHour = new ClaudeStatusLine.Window { Used = 30, ResetsAt = now.AddHours(3) } });
                var borrowed = ClaudeProvider.ForCli().Fetch(false, split);
                t.Near("終端機帳號：官方 30% + 之後的 30 萬 token（先借用桌面版的比例 1e-5）≈ 33%", 33, borrowed.Meters.First(m => m.Key == "fh").Used, 0.01);
                t.Check("註明是推算、比例是借來的", borrowed.Source == "即時推算" && borrowed.Note.Contains("借用"), borrowed.Note);
                // …then with its own, once two readings in a window are far enough apart
                File.Delete(ClaudeStatusLine.FileOverride);
                WriteLines(Path.Combine(root, "projects", "D--sdk", "sdk.jsonl"), new[] { From("sdk-cli", Reply("msg_s0", "req_s0", now.AddMinutes(-80), "claude-opus-4-5", 1000000, 0, 0, 0, null)) });
                ClaudeStatusLine.Save(new ClaudeStatusLine.Data { ObservedAt = now.AddMinutes(-100), FiveHour = new ClaudeStatusLine.Window { Used = 10, ResetsAt = now.AddHours(3) } });
                ClaudeStatusLine.Save(new ClaudeStatusLine.Data { ObservedAt = now.AddMinutes(-60), FiveHour = new ClaudeStatusLine.Window { Used = 30, ResetsAt = now.AddHours(3) } });
                t.Equal("每次的官方數字都留下來（校準用）", 2, ClaudeStatusLine.Load().History.Count);
                var own = ClaudeProvider.ForCli().Fetch(false, split);
                t.Near("自己校準：100 萬 token 用了 20%（2e-5）；30% + 30 萬 token ≈ 36%", 36, own.Meters.First(m => m.Key == "fh").Used, 0.01);
                t.Check("自己的比例存起來，不動桌面版的", File.ReadAllText(ClaudeProvider.CalibrationFile).Contains("\"cli:fh\"") && !own.Note.Contains("借用"), own.Note);

                var noBridge = ClaudeProvider.ForCli().Fetch(false, new AppSettings { ClaudeCliSeparate = true });
                t.Check("Claude CLI 沒開狀態列：說要開哪裡", noBridge.Error != null && noBridge.Error.Contains("狀態列") && !noBridge.Meters.Any(), noBridge.Error);
                var together = new ClaudeProvider().Fetch(false, new AppSettings { ClaudeStatusBridge = true }).Meters.First(m => m.Key == "fh");
                t.Check("沒分開（同一個帳號）：照舊用狀態列較新的官方數字", together.Used >= 30, together.Used + "%");

                t.Equal("設定打開：多一隻 Claude CLI，排在 Claude 後面", "claude,claude-cli,codex",
                        string.Join(",", ProviderRegistry.CreateAll(split).Select(p => p.Id).Take(3)));
                t.Check("設定關著：沒有 Claude CLI", ProviderRegistry.CreateAll(new AppSettings()).All(p => p.Id != ClaudeProvider.CliId));
                split.Save();
                t.Check("設定存得起來", AppSettings.Load().ClaudeCliSeparate);

                // "done / waiting" (#14): the session's origin picks the pet
                var stopCli = AgentHooks.FromClaude(Json.Parse("{\"hook_event_name\":\"Stop\",\"cwd\":\"D:/work\",\"transcript_path\":" + Json.Serialize(term, false) + "}"), now);
                var stopDesk = AgentHooks.FromClaude(Json.Parse("{\"hook_event_name\":\"Stop\",\"cwd\":\"D:/home\",\"transcript_path\":" + Json.Serialize(desk, false) + "}"), now);
                t.Check("做完了：記下對話是從哪裡來的", stopCli.Entry == "sdk-cli" && stopDesk.Entry == "claude-desktop", stopCli.Entry + " / " + stopDesk.Entry);
                t.Check("分開時：終端機的交給 Claude CLI，桌面版的交給 Claude", stopCli.PetId(split) == ClaudeProvider.CliId && stopDesk.PetId(split) == "claude");
                t.Check("沒分開：都交給 Claude", stopCli.PetId(new AppSettings()) == "claude");
                string events = Path.Combine(root, "events.jsonl");
                AgentHooks.Append(events, stopCli);
                t.Equal("事件檔記得來源", "sdk-cli", AgentHooks.ParseLine(File.ReadAllText(events).Trim()).Entry);
            });
        }

        static void Transcripts(TestKit t)
        {
            t.Section("Claude Code 對話紀錄（只讀 token 數）");
            t.Run("ClaudeCodeUsage", () =>
            {
                t.Equal("加權：Opus 輸出 5 倍、寫快取 1.25 倍、讀快取 3.5%", 1000 + 500 + 125 + 35.0, ClaudeCodeUsage.Weight("claude-opus-4-5", 1000, 100, 100, 1000));
                t.Equal("加權：留一小時的寫快取 2 倍（300 裡有 100）", 1.25 * 200 + 2 * 100.0, ClaudeCodeUsage.Weight("claude-opus-4-5", 0, 0, 300, 0, 100));
                t.Equal("加權：Sonnet 0.6 倍", 900.0, ClaudeCodeUsage.Weight("claude-sonnet-4-5", 1000, 100, 0, 0));
                t.Equal("加權：Haiku 0.2 倍", 200.0, ClaudeCodeUsage.Weight("claude-haiku-4-5", 1000, 0, 0, 0));
                // (#43) a model weighs what its API input price says against Opus 4.5's $5
                t.Near("模型的份量：Fable 2 倍", 2, ClaudeCodeUsage.ModelFactor("claude-fable-5-1"), 1e-9);
                t.Near("模型的份量：表上沒有的新版，照同一系列（mythos-5-9 → mythos-5）", 2, ClaudeCodeUsage.ModelFactor("claude-mythos-5-9"), 1e-9);
                // (#57) measured on the desktop app's weekly readings: the 5.2 models count 3.5 × and 3 × Opus 5.5, not their API price's 2 ×
                t.Check("實測的份量：Fable 5.2 是 Opus 5.5 的 3.5 倍、Mythos 5.2 是 3 倍（API 價格只有 2 倍）",
                        Math.Abs(ClaudeCodeUsage.ModelFactor("claude-fable-5-2") / ClaudeCodeUsage.ModelFactor("claude-opus-5-5") - 3.5) < 1e-9
                        && Math.Abs(ClaudeCodeUsage.ModelFactor("claude-mythos-5-2") / ClaudeCodeUsage.ModelFactor("claude-opus-5-5") - 3) < 1e-9
                        && Math.Abs(ApiPrices.For("claude-fable-5-2").Input / ApiPrices.For("claude-opus-5-5").Input - 2) < 1e-9);
                t.Check("實測的份量只認那個型號（附日期的也算，fable-5-20… 不算）",
                        ClaudeCodeUsage.ModelFactor("claude-fable-5-2-20270101") == 2.8 && ClaudeCodeUsage.ModelFactor("claude-fable-5-29") != 2.8);
                t.Near("模型的份量：Opus 5.5 0.8 倍", 0.8, ClaudeCodeUsage.ModelFactor("claude-opus-5-5"), 1e-9);
                t.Near("模型的份量：Opus 4.1 3 倍", 3, ClaudeCodeUsage.ModelFactor("claude-opus-4-1-20250805"), 1e-9);
                t.Check("模型的份量：價格表不認得的照家族（Sonnet 0.6、Haiku 0.2、其他 1）",
                        ClaudeCodeUsage.ModelFactor("claude-sonnet-9") == 0.6 && ClaudeCodeUsage.ModelFactor("claude-haiku-9") == 0.2 && ClaudeCodeUsage.ModelFactor("someone-else") == 1);

                string root = t.TempDir("claude-config");
                Environment.SetEnvironmentVariable("CLAUDE_CONFIG_DIR", root);
                t.Equal("對話紀錄資料夾跟著 CLAUDE_CONFIG_DIR", Path.Combine(root, "projects"), ClaudeCodeUsage.Root);
                var now = DateTime.UtcNow;
                string file = Path.Combine(root, "projects", "D--proj-a", "session-1.jsonl");
                var lines = new List<string>
                {
                    Reply("msg_a1", "req_a1", now.AddMinutes(-60), "claude-opus-4-5", 1000, 100, 0, 0, "first block"),
                    Reply("msg_a1", "req_a1", now.AddMinutes(-60), "claude-opus-4-5", 1000, 200, 0, 0, "second block, same reply"),
                    "{\"type\":\"user\",\"timestamp\":\"" + TestKit.Iso(now.AddMinutes(-50)) + "\",\"message\":{\"role\":\"user\",\"content\":\"\\\"usage\\\":{\\\"input_tokens\\\":999999}\"}}",
                    Reply("msg_syn", "req_syn", now.AddMinutes(-45), "<synthetic>", 5000, 0, 0, 0, null),
                    Reply("msg_a2", "req_a2", now.AddMinutes(-30), "claude-sonnet-4-5", 10000, 0, 0, 0, null),
                    Reply("msg_old", "req_old", now.AddDays(-ClaudeProvider.CalibrationDays - 1), "claude-opus-4-5", 70000, 0, 0, 0, "older than the calibration looks"),
                    Reply("msg_big", "req_big", now.AddMinutes(-20), "claude-haiku-4-5", 5000, 0, 0, 0, new string('x', 200000)),
                    Reply(null, null, now.AddMinutes(-10), "claude-opus-4-5", 300, 0, 0, 0, "no ids"),
                    "not json at all",
                    "",
                };
                WriteLines(file, lines);
                // a reply that is still being written: no newline yet
                File.AppendAllText(file, Reply("msg_part", "req_part", now.AddMinutes(-5), "claude-opus-4-5", 700, 0, 0, 0, null), new UTF8Encoding(false));

                var u = new ClaudeCodeUsage();
                u.Update();
                t.Equal("重複的回覆只算一次（取最大）、跳過使用者訊息與 synthetic、過期的", 4, u.Count);
                t.Near("總量：2000 + 6000 + 1000（200 KB 的長行）+ 300", 9300, u.Sum(now.AddHours(-2), now), 0.001);
                t.Close("第一筆回覆的時間", now.AddMinutes(-60), u.FirstAfter(now.AddHours(-2), now), TimeSpan.FromSeconds(1));
                t.Check("區間外沒有回覆", u.FirstAfter(now.AddMinutes(-9), now) == null);

                File.AppendAllText(file, "\n", new UTF8Encoding(false));
                u.Update();
                t.Equal("寫完的那一行下次讀到", 5, u.Count);
                t.Near("加上 700", 10000, u.Sum(now.AddHours(-2), now), 0.001);
                u.Update();
                t.Equal("沒有新內容：不重複計算", 5, u.Count);

                string file2 = Path.Combine(root, "projects", "D--proj-b", "session-2.jsonl");
                WriteLines(file2, new[] { Reply("msg_b1", "req_b1", now.AddMinutes(-15), "claude-opus-4-5", 111, 0, 0, 0, null) });
                string stale = Path.Combine(root, "projects", "D--proj-c", "session-3.jsonl");
                WriteLines(stale, new[] { Reply("msg_c1", "req_c1", now.AddMinutes(-15), "claude-opus-4-5", 5000, 0, 0, 0, null) });
                File.SetLastWriteTimeUtc(stale, now.AddDays(-ClaudeProvider.CalibrationDays - 1));
                u.Update();
                t.Equal("其他專案的紀錄也算；太久（超過校準看的天數）沒動的檔案不讀", 6, u.Count);

                WriteLines(file, new[] { Reply("msg_new", "req_new", now.AddMinutes(-2), "claude-opus-4-5", 50, 0, 0, 0, null) });
                u.Update();
                t.Equal("檔案被改短（重寫）：從頭再讀", 7, u.Count);
            });
        }

        static void History(TestKit t)
        {
            t.Section("Claude 桌面版用量紀錄");
            t.Run("History", () =>
            {
                var now = WholeSecond(DateTime.UtcNow);
                var list = new List<Dictionary<string, object>>
                {
                    Sample(now.AddMinutes(-30), "org-new", 5, 20),
                    Sample(now.AddMinutes(-90), "org-old", 50, 70),
                    Sample(now.AddMinutes(-60), null, 3, 18),
                    Sample(now.AddMinutes(-15), "org-new", 7, 21),
                };
                list.Add(new Dictionary<string, object> { { "t", Json.ToUnixMs(now) }, { "org", "org-new" } });   // no "u": ignored
                var parsed = ClaudeProvider.ParseHistory(Json.Serialize(new Dictionary<string, object> { { "samples", list } }, false));
                t.Equal("只留最新組織（和沒寫組織）的紀錄", 3, parsed.Count);
                t.Check("依時間排序", parsed.Count == 3 && parsed[0].T < parsed[1].T && parsed[1].T < parsed[2].T);
                t.Equal("空檔案 → 沒有紀錄", 0, ClaudeProvider.ParseHistory("").Count);

                t.Equal("整點四捨五入：10:29 → 10:00", new DateTime(2026, 9, 24, 10, 0, 0, DateTimeKind.Utc), ClaudeProvider.RoundToHour(new DateTime(2026, 9, 24, 10, 29, 0, DateTimeKind.Utc)));
                t.Equal("整點四捨五入：10:30 → 11:00", new DateTime(2026, 9, 24, 11, 0, 0, DateTimeKind.Utc), ClaudeProvider.RoundToHour(new DateTime(2026, 9, 24, 10, 30, 0, DateTimeKind.Utc)));

                // the weekly limit dropped back to zero at the same moment in three different weeks
                var r0 = new DateTime(now.Year, now.Month, now.Day, now.Hour, 0, 0, DateTimeKind.Utc).AddDays(-20);
                var samples = new List<ClaudeProvider.Sample>();
                Action<DateTime, double> add = (at, v) =>
                {
                    var s = new ClaudeProvider.Sample { T = Json.ToUnixMs(at) };
                    s.U["sd"] = v;
                    samples.Add(s);
                };
                for (int k = 0; k < 3; k++)
                {
                    var rk = r0.AddDays(7 * k);
                    add(rk.AddDays(-3), 10);
                    add(rk.AddDays(-1), 30);
                    add(rk.AddMinutes(-10), 45);
                    add(rk.AddMinutes(5), 0);
                    add(rk.AddDays(1), 5);
                }
                var est = ClaudeProvider.EstimateFixedSchedule(samples, "sd", 10080);
                t.Equal("每週固定重置：從三次歸零推回同一個時刻（下一次）", r0.AddDays(21), ClaudeProvider.RoundToHour(est));
                t.Check("沒有歸零紀錄：推不出固定時刻", ClaudeProvider.EstimateFixedSchedule(samples.Take(3).ToList(), "sd", 10080) == null);
                // (#43) the desktop app writes a sample when the limit resets (23:00); the week before it was closed then
                var r1 = new DateTime(now.Year, now.Month, now.Day, now.Hour, 0, 0, DateTimeKind.Utc).AddDays(-3);
                var onReset = new List<ClaudeProvider.Sample>();
                Action<DateTime, double> add2 = (at, v) =>
                {
                    var x = new ClaudeProvider.Sample { T = Json.ToUnixMs(at) };
                    x.U["sd"] = v;
                    onReset.Add(x);
                };
                add2(r1.AddDays(-7).AddHours(-8), 97);
                add2(r1.AddDays(-7).AddHours(29), 0);
                add2(r1.AddMinutes(-96), 100);
                add2(r1, 0);
                add2(r1.AddDays(1), 20);
                t.Equal("每週重置：歸零那筆剛好在整點，就是那個整點（不是區間中間早一小時）", r1.AddDays(7), ClaudeProvider.RoundToHour(ClaudeProvider.EstimateFixedSchedule(onReset, "sd", 10080)));

                DateTime? next;
                var local = DateTime.Now;
                foreach (var c in new[] { new object[] { "Thu 23:00", DayOfWeek.Thursday, 23, 0 }, new object[] { "週四 23:00", DayOfWeek.Thursday, 23, 0 },
                                          new object[] { "fri 4pm", DayOfWeek.Friday, 16, 0 }, new object[] { "星期日 9:30", DayOfWeek.Sunday, 9, 30 } })
                {
                    bool ok = ClaudeProvider.TryParseWeekly((string)c[0], out next);
                    var l = next.HasValue ? next.Value.ToLocalTime() : DateTime.MinValue;
                    t.Check("每週重置時間「" + c[0] + "」", ok && l.DayOfWeek == (DayOfWeek)c[1] && l.Hour == (int)c[2] && l.Minute == (int)c[3] && l > local && l <= local.AddDays(7),
                        next.HasValue ? l.ToString("ddd HH:mm") : "無法解析");
                }
                t.Check("每週重置時間：亂寫、25 點、空白都不接受",
                    !ClaudeProvider.TryParseWeekly("abc", out next) && !ClaudeProvider.TryParseWeekly("Thu 25:00", out next) && !ClaudeProvider.TryParseWeekly("", out next));
            });
        }

        /// <summary>(#43) The exchange rate between tokens and percentage points: another plan, another model.</summary>
        static void Rate(TestKit t)
        {
            t.Section("Claude 推算的換算比例（換方案、換模型）");
            t.Run("Rate", () =>
            {
                Func<double, double, double[]> pr = (w, rise) => new[] { w, rise };
                t.Near("最近的紀錄比之前少 5 倍（Pro 換成 Max）：只看最近的", 2e-6,
                       ClaudeProvider.Fit(new List<double[]> { pr(1e6, 10), pr(1e6, 10), pr(1e6, 2), pr(1e6, 2) }), 1e-12);
                t.Near("最近的紀錄多 5 倍（換回 Pro）：也只看最近的", 1e-5,
                       ClaudeProvider.Fit(new List<double[]> { pr(1e6, 2), pr(1e6, 2), pr(1e6, 10) }), 1e-12);
                t.Near("改變之後已經有兩段紀錄：從改變的那一刻算起（不被前一段拉高）", 8e-6,
                       ClaudeProvider.Fit(new List<double[]> { pr(1e6, 28), pr(1e6, 28), pr(2e6, 16), pr(2e6, 16) }), 1e-12);
                t.Near("差不到 2 倍：全部一起算", 9e-6, ClaudeProvider.Fit(new List<double[]> { pr(1e6, 10), pr(1e6, 8) }), 1e-12);
                t.Near("之前的證據不夠：全部一起算", 3e-6, ClaudeProvider.Fit(new List<double[]> { pr(1e6, 1), pr(1e6, 5) }), 1e-12);
                t.Equal("總共只升 3 點：證據不夠", 0.0, ClaudeProvider.Fit(new List<double[]> { pr(1e6, 3) }));

                // the rises of 5 hours against weekly, as the desktop app recorded them (#43): 32/5 and 13/2
                var now = WholeSecond(DateTime.UtcNow);
                var hist = new List<ClaudeProvider.Sample>();
                Action<DateTime, double, double> at = (when, fh, sd) =>
                {
                    var x = new ClaudeProvider.Sample { T = Json.ToUnixMs(when) };
                    x.U["fh"] = fh;
                    x.U["sd"] = sd;
                    hist.Add(x);
                };
                at(now.AddDays(-19), 0, 0);
                at(now.AddDays(-19).AddMinutes(131), 32, 5);
                at(now.AddDays(-12), 92, 38);
                at(now.AddDays(-12).AddMinutes(5), 100, 39);
                at(now.AddDays(-11), 0, 55);
                at(now.AddDays(-11).AddMinutes(23), 13, 57);
                at(now.AddDays(-11).AddMinutes(90), 0, 57);
                t.Near("5 小時對每週：同一輪 5 小時裡兩邊升的點數（45 / 7）", 45.0 / 7, ClaudeProvider.FiveHourPerWeekly(hist) ?? 0, 1e-9);
                t.Check("每週只升 2 點：還看不出來", ClaudeProvider.FiveHourPerWeekly(hist.Skip(4).ToList()) == null);

                // Pro until three days ago, Max since: the weekly number fell from 50% to 10% and now rises 5× slower
                string root = t.TempDir("claude-plan");
                Environment.SetEnvironmentVariable("CLAUDE_CONFIG_DIR", root);
                string history = Path.Combine(root, "plan-usage-history.json");
                ClaudeProvider.HistoryOverride = history;
                File.Delete(ClaudeProvider.CalibrationFile);
                ClaudeProvider.ForgetCalibration();
                var d3 = now.AddDays(-3);
                var d1 = now.AddDays(-1);
                WriteHistory(history, new List<Dictionary<string, object>>
                {
                    Sample(now.AddDays(-10), null, 0, 20), Sample(now.AddDays(-10).AddHours(1), null, 26, 24),   // 5 hours: 6.5 × weekly
                    Sample(d3, null, 0, 30), Sample(d3.AddHours(12), null, 0, 50),   // Pro: 2M tokens, 20 points
                    Sample(d1, null, 0, 10), Sample(d1.AddHours(12), null, 0, 14),   // Max: 2M tokens, 4 points
                });
                WriteLines(Path.Combine(root, "projects", "D--w", "s.jsonl"), new[]
                {
                    Reply("msg_p0", "req_p0", d3.AddHours(3), "claude-opus-4-5", 2000000, 0, 0, 0, null),
                    Reply("msg_m0", "req_m0", d1.AddHours(3), "claude-opus-4-5", 1000000, 0, 0, 0, null),
                    Reply("msg_m1", "req_m1", d1.AddHours(9), "claude-opus-4-5", 1000000, 0, 0, 0, null),
                    Reply("msg_n0", "req_n0", now.AddMinutes(-30), "claude-opus-4-5", 500000, 0, 0, 0, null),
                });
                var p = new ClaudeProvider();
                var s = p.Fetch(false, new AppSettings());
                var fh = s.Meters.First(m => m.Key == "fh");
                var sd = s.Meters.First(m => m.Key == "sd");
                t.Near("換成 Max 之後：每週用 Max 的比例（4 點 / 200 萬 token），不是混著 Pro 的", 2e-6, p.LastK7 ?? 0, 1e-12);
                t.Near("每週：10% → 14% + 50 萬 token × 2e-6 ≈ 15%", 15, sd.Used, 0.01);
                t.Near("5 小時沒有相隔夠近的紀錄：每週的比例 × 6.5", 1.3e-5, p.LastK5 ?? 0, 1e-12);
                t.Near("5 小時：50 萬 token × 1.3e-5 ≈ 6.5%", 6.5, fh.Used, 0.01);
                t.Check("5 小時對每週的倍數存起來了", File.ReadAllText(ClaudeProvider.CalibrationFile).Contains("\"fh/sd\""));
                p.Dispose();

                // a day on Fable and a day on Opus 5.5 at the same plan rate: the same weighted tokens per point
                var fable = ClaudeCodeUsage.Weight("claude-fable-5-1", 100000, 0, 0, 0);
                var opus = ClaudeCodeUsage.Weight("claude-opus-5-5", 100000, 0, 0, 0);
                t.Check("同樣的 token：Fable 算 Opus 5.5 的 2.5 倍", Math.Abs(fable / opus - 2.5) < 1e-9, fable + " / " + opus);
            });
        }

        /// <summary>(#57) Where the 5-hour window starts, the hour-long cache writes, and how far the estimate was off.</summary>
        static void Accuracy(TestKit t)
        {
            t.Section("Claude 推算的偏差（#57）");
            t.Run("Accuracy", () =>
            {
                var r = new DateTime(2026, 12, 3, 7, 38, 59, DateTimeKind.Utc);
                t.Equal("5 小時從第一個請求所在的 10 分鐘起算（15:38:59 → 15:30，官方 20:30 重置）", new DateTime(2026, 12, 3, 7, 30, 0, DateTimeKind.Utc), ClaudeProvider.WindowStart(r));
                t.Equal("剛好在整 10 分鐘：就是那一刻", new DateTime(2026, 12, 3, 7, 50, 0, DateTimeKind.Utc), ClaudeProvider.WindowStart(new DateTime(2026, 12, 3, 7, 50, 0, DateTimeKind.Utc)));

                var now = WholeSecond(DateTime.UtcNow);
                string root = t.TempDir("claude-accuracy");
                Environment.SetEnvironmentVariable("CLAUDE_CONFIG_DIR", root);
                string transcript = Path.Combine(root, "projects", "D--w", "s.jsonl");
                // Claude Code notes how much of a cache write is kept an hour (2 × input instead of 1.25 ×)
                string hourLong = Reply("msg_h", "req_h", now.AddMinutes(-5), "claude-opus-4-5", 0, 0, 1000, 0, null)
                    .Replace("\"cache_read_input_tokens\":0", "\"cache_read_input_tokens\":0,\"cache_creation\":{\"ephemeral_5m_input_tokens\":0,\"ephemeral_1h_input_tokens\":1000}");
                WriteLines(transcript, new[] { hourLong });
                var u = new ClaudeCodeUsage();
                u.Update();
                t.Near("對話紀錄裡留一小時的寫快取：算 2 倍", 2000, u.Sum(now.AddHours(-1), now), 0.001);

                // four rises of the weekly number, 2M tokens each: 10, 10, 11 and 10 points. Before each reading, the estimate
                // showed the reading before plus the tokens at the rate known then: 30 (right), 40 (1 low), 51.33 (0.33 high)
                string history = Path.Combine(root, "plan-usage-history.json");
                ClaudeProvider.HistoryOverride = history;
                File.Delete(ClaudeProvider.CalibrationFile);
                ClaudeProvider.ForgetCalibration();
                var samples = new List<Dictionary<string, object>>();
                var replies = new List<string>();
                double[] values = { 10, 20, 30, 41, 51 };
                for (int i = 0; i < values.Length; i++)
                {
                    var day = now.AddDays(-5 + i);
                    samples.Add(Sample(day, null, null, values[i]));
                    if (i + 1 < values.Length)
                    {
                        samples.Add(Sample(day.AddHours(12), null, null, values[i + 1]));
                        replies.Add(Reply("msg_a" + i, "req_a" + i, day.AddHours(3), "claude-opus-4-5", 1000000, 0, 0, 0, null));
                        replies.Add(Reply("msg_b" + i, "req_b" + i, day.AddHours(9), "claude-opus-4-5", 1000000, 0, 0, 0, null));
                    }
                }
                replies.Add(Reply("msg_now", "req_now", now.AddMinutes(-30), "claude-opus-4-5", 100000, 0, 0, 0, null));
                WriteHistory(history, samples);
                WriteLines(transcript, replies);
                var p = new ClaudeProvider();
                var s = p.Fetch(false, new AppSettings());
                ClaudeProvider.Accuracy a;
                t.Check("回推每一筆官方紀錄：第一筆之前還沒有比例，其餘三筆都比到", p.LastAccuracy != null && p.LastAccuracy.TryGetValue("sd", out a) && a.Count == 3,
                        p.LastAccuracy == null ? "null" : string.Join(", ", p.LastAccuracy.Select(kv => kv.Key + " " + kv.Value.Count)));
                a = p.LastAccuracy != null && p.LastAccuracy.ContainsKey("sd") ? p.LastAccuracy["sd"] : new ClaudeProvider.Accuracy();
                t.Near("平均相差（0 + 1 + 0.33）/ 3", 4.0 / 9, a.Mean, 1e-6);
                t.Near("最多差 1 點", 1, a.Max, 1e-6);
                t.Near("偏低為負：（0 − 1 + 0.33）/ 3", -2.0 / 9, a.Bias, 1e-6);
                t.Check("說明裡寫出推算最近差多少", s.Note != null && s.Note.Contains("每週的推算與最近 3 筆官方紀錄平均相差 0.4 點"), s.Note);
                p.Dispose();

                var off = new ClaudeProvider();
                off.Fetch(false, new AppSettings { ClaudeEstimate = false });
                t.Check("關掉推算：不回推", off.LastAccuracy == null);
                off.Dispose();
            });
        }

        static void Estimate(TestKit t)
        {
            t.Section("Claude 即時推算（桌面版紀錄 + 對話紀錄）");
            t.Run("Estimate", () =>
            {
                var now = WholeSecond(DateTime.UtcNow);
                string root = t.TempDir("claude-live");
                Environment.SetEnvironmentVariable("CLAUDE_CONFIG_DIR", root);
                string history = Path.Combine(root, "plan-usage-history.json");
                ClaudeProvider.HistoryOverride = history;
                string transcript = Path.Combine(root, "projects", "D--work", "s.jsonl");

                // desktop samples every 15 minutes; between two samples Claude Code used 200k weighted tokens
                var t0 = now.AddMinutes(-70);
                var samples = new List<Dictionary<string, object>>();
                var replies = new List<string>();
                for (int i = 0; i < 5; i++)
                {
                    var ti = t0.AddMinutes(15 * i);
                    samples.Add(Sample(ti, "org", 2 * i, 20 + 1.5 * i));
                    if (i < 4)
                    {
                        replies.Add(Reply("msg_" + i + "a", "req_" + i + "a", ti.AddMinutes(3), "claude-opus-4-5", 100000, 0, 0, 0, null));
                        replies.Add(Reply("msg_" + i + "b", "req_" + i + "b", ti.AddMinutes(9), "claude-opus-4-5", 100000, 0, 0, 0, null));
                    }
                }
                var last = t0.AddMinutes(60);
                // after the last desktop sample: 300k more
                replies.Add(Reply("msg_5a", "req_5a", last.AddMinutes(2), "claude-opus-4-5", 150000, 0, 0, 0, null));
                replies.Add(Reply("msg_5b", "req_5b", last.AddMinutes(5), "claude-opus-4-5", 150000, 0, 0, 0, null));
                WriteHistory(history, samples);
                WriteLines(transcript, replies);

                var p = new ClaudeProvider();
                var s = p.Fetch(false, new AppSettings());
                var fh = s.Meters.FirstOrDefault(m => m.Key == "fh");
                var sd = s.Meters.FirstOrDefault(m => m.Key == "sd");
                t.Check("有 5 小時和每週兩個額度（依序）", s.Meters.Count == 2 && s.Meters[0] == fh && s.Meters[1] == sd && fh.Label == "5 小時" && sd.ShortLabel == "週");
                t.Near("校準：每 1% ≈ 10 萬加權 token（5 小時）", 1e-5, p.LastK5 ?? 0, 1e-9);
                t.Near("校準：每週", 7.5e-6, p.LastK7 ?? 0, 1e-9);
                t.Near("5 小時：8% + 之後的 30 萬 token ≈ 11%", 11, fh.Used, 0.01);
                t.Near("每週：26% + 2.25% ≈ 28.25%", 28.25, sd.Used, 0.01);
                t.Check("推算的數字有標記", fh.UsedApprox && sd.UsedApprox && s.Source == "即時推算" && !s.Stale);
                t.Equal("5 小時重置 = 第一則回覆所在的 10 分鐘 + 5 小時", TenMinutes(t0.AddMinutes(3)).AddHours(5), fh.ResetsAt);
                t.Equal("每週重置：推到整點", ClaudeProvider.RoundToHour(t0.AddMinutes(-7.5).AddDays(7)), sd.ResetsAt);
                t.Contains("說明文字", s.Note, "推算");
                p.Dispose();

                var off = new ClaudeProvider();
                var s2 = off.Fetch(false, new AppSettings { ClaudeEstimate = false });
                var fh2 = s2.Meters.First(m => m.Key == "fh");
                t.Check("關掉推算：只用桌面版的數字", fh2.Used == 8 && !fh2.UsedApprox && s2.Source == "Claude 桌面版快取" && off.LastK5 == null);
                t.Equal("關掉推算：重置時間取兩筆紀錄中間", t0.AddMinutes(7.5).AddHours(5), fh2.ResetsAt);
                off.Dispose();

                var manual = new ClaudeProvider();
                var s3 = manual.Fetch(false, new AppSettings { ClaudeWeeklyReset = "週四 23:00" });
                DateTime? thu;
                ClaudeProvider.TryParseWeekly("週四 23:00", out thu);
                var sd3 = s3.Meters.First(m => m.Key == "sd");
                t.Check("手動填的每週重置時間", !sd3.ResetApprox && thu.HasValue && sd3.ResetsAt.HasValue && Math.Abs((sd3.ResetsAt.Value - thu.Value).TotalMinutes) < 1);
                manual.Dispose();

                // the desktop app has been closed for 5½ hours: the 5-hour window ended in the meantime
                string root2 = t.TempDir("claude-closed");
                Environment.SetEnvironmentVariable("CLAUDE_CONFIG_DIR", root2);
                string history2 = Path.Combine(root2, "plan-usage-history.json");
                ClaudeProvider.HistoryOverride = history2;
                var s0 = now.AddHours(-6);
                WriteHistory(history2, new List<Dictionary<string, object>>
                {
                    Sample(s0, null, 0, 10), Sample(s0.AddMinutes(15), null, 10, 12), Sample(s0.AddMinutes(30), null, 20, 14),
                });
                WriteLines(Path.Combine(root2, "projects", "D--w", "s.jsonl"), new[]
                {
                    Reply("msg_c0", "req_c0", s0.AddMinutes(5), "claude-opus-4-5", 100000, 0, 0, 0, null),
                    Reply("msg_c1", "req_c1", s0.AddMinutes(20), "claude-opus-4-5", 100000, 0, 0, 0, null),
                    Reply("msg_c2", "req_c2", now.AddMinutes(-20), "claude-opus-4-5", 50000, 0, 0, 0, null),
                });
                var closed = new ClaudeProvider();
                var s4 = closed.Fetch(false, new AppSettings());
                var fh4 = s4.Meters.First(m => m.Key == "fh");
                var sd4 = s4.Meters.First(m => m.Key == "sd");
                t.Check("5 小時在桌面版關著時結束了：歸零", fh4.WasReset);
                t.Near("新的 5 小時只算結束後的用量（5 萬 token ≈ 5%）", 5, fh4.Used, 0.01);
                t.Equal("新的 5 小時從結束後第一則回覆起算", TenMinutes(now.AddMinutes(-20)).AddHours(5), fh4.ResetsAt);
                t.Near("每週照常累加：14% + 1%", 15, sd4.Used, 0.01);
                t.Check("桌面版很久沒記錄：照樣用 token 推算，不標成舊資料", !s4.Stale && s4.Source == "即時推算" && s4.Note.Contains("推算"), s4.Note);
                closed.Dispose();

                // recent desktop versions write a sample only now and then (mostly when they start): a weekly window can be
                // calibrated on samples hours apart, a 5-hour one can't — then the last saved calibration is used (user report:
                // the pet showed the 02:31 sample all day, 5 hours "0%" while 21% was used)
                string root3 = t.TempDir("claude-sparse");
                Environment.SetEnvironmentVariable("CLAUDE_CONFIG_DIR", root3);
                string history3 = Path.Combine(root3, "plan-usage-history.json");
                ClaudeProvider.HistoryOverride = history3;
                File.Delete(ClaudeProvider.CalibrationFile);
                ClaudeProvider.ForgetCalibration();
                var a3 = now.AddHours(-20);
                var b3 = now.AddHours(-8);
                WriteHistory(history3, new List<Dictionary<string, object>> { Sample(a3, null, 0, 10), Sample(b3, null, 0, 16) });
                WriteLines(Path.Combine(root3, "projects", "D--w", "s.jsonl"), new[]
                {
                    Reply("msg_s0", "req_s0", a3.AddHours(2), "claude-opus-4-5", 300000, 0, 0, 0, null),
                    Reply("msg_s1", "req_s1", a3.AddHours(6), "claude-opus-4-5", 300000, 0, 0, 0, null),
                    Reply("msg_s2", "req_s2", now.AddHours(-1), "claude-opus-4-5", 100000, 0, 0, 0, null),
                });
                var sparse = new ClaudeProvider();
                var s5 = sparse.Fetch(false, new AppSettings());
                var sd5 = s5.Meters.First(m => m.Key == "sd");
                var fh5 = s5.Meters.First(m => m.Key == "fh");
                t.Near("紀錄相隔 12 小時：每週額度照樣能校準（6% / 60 萬 token）", 1e-5, sparse.LastK7 ?? 0, 1e-9);
                t.Near("每週：16% + 10 萬 token ≈ 17%", 17, sd5.Used, 0.01);
                t.Check("5 小時沒有相隔夠近的紀錄、也沒有存下的校準：不推算", sparse.LastK5 == null && fh5.Used == 0 && !fh5.UsedApprox);
                t.Check("用了 Claude Code 卻推算不出 5 小時：標成舊資料並說明", s5.Stale && s5.Note.Contains("還沒有足夠的紀錄"), s5.Note);
                t.Check("……並說明要等桌面版再記錄一次（#31）", s5.Note.Contains("要等桌面版再記錄一次"), s5.Note);
                sparse.Dispose();

                TestKit.WriteFile(ClaudeProvider.CalibrationFile, "{ \"fh\": { \"k\": 2e-5, \"at\": \"2026-10-01T06:00:00Z\" } }");
                ClaudeProvider.ForgetCalibration();
                var saved = new ClaudeProvider();
                var s6 = saved.Fetch(false, new AppSettings());
                var fh6 = s6.Meters.First(m => m.Key == "fh");
                t.Near("沒有新的校準：用上次存下的（5 小時）", 2e-5, saved.LastK5 ?? 0, 1e-12);
                t.Near("5 小時：0% + 10 萬 token × 2e-5 ≈ 2%", 2, fh6.Used, 0.01);
                t.Check("全部推算得出來：不是舊資料", fh6.UsedApprox && !s6.Stale && s6.Note.Contains("推算"), s6.Note);
                t.Check("新的每週校準存起來了", File.ReadAllText(ClaudeProvider.CalibrationFile).Contains("\"sd\""));
                saved.Dispose();

                // a busy day after an idle sample: one 5-hour window opened and ran out, the next one is running now
                // (user report: the reset stayed at 15:20 — "about to reset" — all afternoon, 86% used while 22% was)
                string root7 = t.TempDir("claude-chain");
                Environment.SetEnvironmentVariable("CLAUDE_CONFIG_DIR", root7);
                string history7 = Path.Combine(root7, "plan-usage-history.json");
                ClaudeProvider.HistoryOverride = history7;
                WriteHistory(history7, new List<Dictionary<string, object>> { Sample(now.AddHours(-14), null, 0, 10) });
                string transcript7 = Path.Combine(root7, "projects", "D--w", "s.jsonl");
                WriteLines(transcript7, new[]
                {
                    Reply("msg_w0", "req_w0", now.AddHours(-7), "claude-opus-4-5", 100000, 0, 0, 0, null),
                    Reply("msg_w1", "req_w1", now.AddHours(-6), "claude-opus-4-5", 100000, 0, 0, 0, null),
                    Reply("msg_w2", "req_w2", now.AddMinutes(-90), "claude-opus-4-5", 50000, 0, 0, 0, null),
                    Reply("msg_w3", "req_w3", now.AddMinutes(-10), "claude-opus-4-5", 50000, 0, 0, 0, null),
                });
                var chain = new ClaudeProvider();
                var fh7 = chain.Fetch(false, new AppSettings()).Meters.First(m => m.Key == "fh");
                t.Equal("上一輪 5 小時結束後：重置時間接到這一輪（第一則回覆 + 5 小時）", TenMinutes(now.AddMinutes(-90)).AddHours(5), fh7.ResetsAt);
                t.Near("只算這一輪的用量：10 萬 token × 2e-5 ≈ 2%", 2, fh7.Used, 0.01);
                t.Check("中間有一輪跑完：標成重置過", fh7.WasReset && fh7.ResetsAt > now);
                chain.Dispose();

                WriteLines(transcript7, new[] { Reply("msg_w0", "req_w0", now.AddHours(-7), "claude-opus-4-5", 100000, 0, 0, 0, null) });
                var ended7 = new ClaudeProvider();
                var fh8 = ended7.Fetch(false, new AppSettings()).Meters.First(m => m.Key == "fh");
                t.Check("那一輪也結束了、之後沒再用：歸零、沒有在倒數", fh8.Used == 0 && fh8.ResetsAt == null && fh8.WasReset,
                        fh8.Used + "% " + fh8.ResetsAt);
                ended7.Dispose();

                // the window seen in the desktop sample ran out, then another one, and a third is running now
                WriteHistory(history7, new List<Dictionary<string, object>> { Sample(now.AddHours(-11), null, 10, 10) });
                WriteLines(transcript7, new[]
                {
                    Reply("msg_x0", "req_x0", now.AddHours(-11).AddMinutes(-5), "claude-opus-4-5", 100000, 0, 0, 0, null),
                    Reply("msg_x1", "req_x1", now.AddHours(-6).AddMinutes(10), "claude-opus-4-5", 100000, 0, 0, 0, null),
                    Reply("msg_x2", "req_x2", now.AddMinutes(-30), "claude-opus-4-5", 50000, 0, 0, 0, null),
                });
                var third = new ClaudeProvider();
                var fh9 = third.Fetch(false, new AppSettings()).Meters.First(m => m.Key == "fh");
                t.Equal("桌面版看到的那輪、下一輪都結束了：接到現在這一輪", TenMinutes(now.AddMinutes(-30)).AddHours(5), fh9.ResetsAt);
                t.Near("只算現在這一輪：5 萬 token × 2e-5 ≈ 1%", 1, fh9.Used, 0.01);
                third.Dispose();

                // the reply that opens the window right on its start (no seconds) counts too: the start is cut to 10 minutes
                // (#57; to the minute before), and the tests above failed on CI whenever they ran at hh:mm:00
                var onMinute = TenMinutes(now);
                WriteLines(transcript7, new[] { Reply("msg_y0", "req_y0", onMinute.AddMinutes(-30), "claude-opus-4-5", 50000, 0, 0, 0, null) });
                var exact = new ClaudeProvider();
                var fh10 = exact.Fetch(false, new AppSettings()).Meters.First(m => m.Key == "fh");
                t.Near("上一輪結束後、剛好在整 10 分鐘的第一則回覆也算進新的一輪（5 萬 token ≈ 1%）", 1, fh10.Used, 0.01);
                exact.Dispose();
                WriteHistory(history7, new List<Dictionary<string, object>> { Sample(now.AddHours(-14), null, 0, 10) });
                WriteLines(transcript7, new[] { Reply("msg_y1", "req_y1", onMinute.AddMinutes(-10), "claude-opus-4-5", 50000, 0, 0, 0, null) });
                var idle = new ClaudeProvider();
                var fh11 = idle.Fetch(false, new AppSettings()).Meters.First(m => m.Key == "fh");
                t.Near("閒置後、剛好在整 10 分鐘的第一則回覆也算（5 萬 token ≈ 1%）", 1, fh11.Used, 0.01);
                t.Equal("……重置時間從那一刻起算", onMinute.AddMinutes(-10).AddHours(5), fh11.ResetsAt);
                idle.Dispose();

                // (#31) the last desktop sample was idle (0%) and no weekly reset was ever seen: say what the numbers can't see
                WriteHistory(history7, new List<Dictionary<string, object>> { Sample(now.AddHours(-3), null, 0, 0) });
                WriteLines(transcript7, new[] { Reply("msg_z0", "req_z0", now.AddMinutes(-30), "claude-opus-4-5", 50000, 0, 0, 0, null) });
                var hinted = new ClaudeProvider();
                var s12 = hinted.Fetch(false, new AppSettings());
                t.Check("5 小時從第一則回覆起算：說明聊天的用量看不到", s12.Note.Contains("聊天或網頁的用量看不到"), s12.Note);
                t.Check("每週重置時間推算不出來：提示可以在設定填", s12.Meters.First(m => m.Key == "sd").ResetsAt == null && s12.Note.Contains("每週重置時間推算不出來"), s12.Note);
                var s13 = hinted.Fetch(false, new AppSettings { ClaudeWeeklyReset = "週四 23:00" });
                t.Check("……填了每週重置時間就不再提示", s13.Meters.First(m => m.Key == "sd").ResetsAt != null && !s13.Note.Contains("每週重置時間推算不出來"), s13.Note);
                hinted.Dispose();

                ClaudeProvider.HistoryOverride = Path.Combine(root2, "missing.json");
                var missing = new ClaudeProvider().Fetch(false, new AppSettings());
                t.Check("找不到紀錄：說明原因", !missing.Meters.Any() && missing.Error.Contains(Os.Linux ? "狀態列" : "找不到用量紀錄"), missing.Error);
                TestKit.WriteFile(history2, "{\"samples\":[]}");
                ClaudeProvider.HistoryOverride = history2;
                var empty = new ClaudeProvider().Fetch(false, new AppSettings());
                t.Check("紀錄是空的：說明原因", empty.Error != null && empty.Error.Contains("空的"), empty.Error);
            });
        }
    }

    /// <summary>Codex: the session logs and the official app-server protocol (against a fake server).</summary>
    static class CodexTests
    {
        internal static string RateLine(DateTime at, string limitId, string limitName, double used5, DateTime reset5, double usedWeek, DateTime resetWeek, string extras)
        {
            return "{\"timestamp\":\"" + TestKit.Iso(at) + "\",\"type\":\"event_msg\",\"payload\":{\"type\":\"token_count\",\"info\":null,\"rate_limits\":{" +
                   (limitId != null ? "\"limit_id\":\"" + limitId + "\"," : "") + (limitName != null ? "\"limit_name\":\"" + limitName + "\"," : "") +
                   "\"primary\":{\"used_percent\":" + used5.ToString(CultureInfo.InvariantCulture) + ",\"window_minutes\":300,\"resets_at\":" + TestKit.Unix(reset5) + "}," +
                   "\"secondary\":{\"used_percent\":" + usedWeek.ToString(CultureInfo.InvariantCulture) + ",\"window_minutes\":10080,\"resets_at\":" + TestKit.Unix(resetWeek) + "}" +
                   (extras ?? "") + "}}}";
        }

        public static void Run(TestKit t)
        {
            string oldHome = Environment.GetEnvironmentVariable("CODEX_HOME");
            try
            {
                Logs(t);
                Live(t);
            }
            finally
            {
                Environment.SetEnvironmentVariable("CODEX_HOME", oldHome);
                CodexProvider.ExeOverride = null;
                CodexProvider.ArgsOverride = null;
            }
        }

        static void Logs(TestKit t)
        {
            t.Section("Codex 本機紀錄（~/.codex/sessions）");
            t.Run("CodexLogs", () =>
            {
                var now = DateTime.UtcNow;
                var local = new AppSettings { CodexLiveMinutes = 0 };
                string home = t.TempDir("codex-home");
                Environment.SetEnvironmentVariable("CODEX_HOME", home);
                string day = Path.Combine(home, "sessions", "2026", "09", "24");
                TestKit.WriteFile(Path.Combine(day, "rollout-1.jsonl"), string.Join("\n", new[]
                {
                    "{\"timestamp\":\"" + TestKit.Iso(now.AddHours(-3)) + "\",\"type\":\"session_meta\",\"payload\":{\"id\":\"x\"}}",
                    RateLine(now.AddHours(-2), null, null, 10, now.AddHours(2), 30, now.AddDays(3), ",\"plan_type\":\"plus\""),
                    RateLine(now.AddHours(-1), null, null, 12, now.AddHours(2), 31, now.AddDays(3),
                        ",\"plan_type\":\"plus\",\"credits\":{\"has_credits\":true,\"unlimited\":false,\"balance\":\"12.5\"},\"rate_limit_reached_type\":\"primary_window\""),
                    RateLine(now.AddHours(-1), "codex_bengalfox", "GPT-5.3-Codex-Spark", 50, now.AddHours(1), 5, now.AddDays(2), null),
                }) + "\n");

                var p = new CodexProvider();
                var s = p.Fetch(false, local);
                t.Check("讀到最新一筆（兩個方案額度）", s.Meters.Count == 4, s.Error ?? s.Meters.Count + " 個額度");
                var m5 = s.Meters.FirstOrDefault(m => m.Key == "codex:300");
                var mw = s.Meters.FirstOrDefault(m => m.Key == "codex:10080");
                t.Check("主要額度在前、數字是最新的", s.Meters.Count > 1 && s.Meters[0] == m5 && m5.Used == 12 && mw != null && mw.Used == 31);
                t.Close("重置時間", now.AddHours(2), m5.ResetsAt, TimeSpan.FromSeconds(2));
                t.Check("其他模型的額度加上名稱", s.Meters.Any(m => m.Key == "codex_bengalfox:300" && m.Label == "GPT-5.3-Codex-Spark 5 小時"));
                t.Equal("方案", "Plus", s.Plan);
                t.Check("額外點數與已達上限寫在說明", s.Note != null && s.Note.Contains("額外點數：12.5") && s.Note.Contains("已達上限：primary window"), s.Note);
                t.Close("資料時間", now.AddHours(-1), s.ObservedAt, TimeSpan.FromSeconds(2));
                t.Equal("來源", "Codex 本機紀錄", s.Source);
                p.Dispose();

                // windows that ended after the log line was written
                string home2 = t.TempDir("codex-expired");
                Environment.SetEnvironmentVariable("CODEX_HOME", home2);
                TestKit.WriteFile(Path.Combine(home2, "sessions", "a", "rollout-2.jsonl"), RateLine(now.AddDays(-2), null, null, 80, now.AddHours(-30), 60, now.AddHours(-1), null) + "\n");
                var e = new CodexProvider().Fetch(false, local);
                var e5 = e.Meters.First(m => m.WindowMinutes == 300);
                var ew = e.Meters.First(m => m.WindowMinutes == 10080);
                t.Check("5 小時已過：歸零、等下次使用才開始計時", e5.Used == 0 && e5.WasReset && e5.ResetsAt == null);
                t.Check("每週已過：歸零、往後推一週", ew.Used == 0 && ew.WasReset && ew.ResetApprox && ew.ResetsAt > now && ew.ResetsAt <= now.AddDays(7));

                // the rate-limit line is far from the end of a big log
                string home3 = t.TempDir("codex-big");
                Environment.SetEnvironmentVariable("CODEX_HOME", home3);
                var big = new StringBuilder();
                big.Append(RateLine(now.AddMinutes(-30), null, null, 7, now.AddHours(3), 9, now.AddDays(4), null)).Append('\n');
                string filler = "{\"timestamp\":\"" + TestKit.Iso(now) + "\",\"type\":\"response_item\",\"payload\":{\"text\":\"" + new string('y', 900) + "\"}}\n";
                while (big.Length < 800 * 1024) big.Append(filler);
                TestKit.WriteFile(Path.Combine(home3, "sessions", "b", "rollout-3.jsonl"), big.ToString());
                var b = new CodexProvider().Fetch(false, local);
                t.Check("大檔案：往前多讀一段也找得到", b.Meters.Any(m => m.Key == "codex:300" && m.Used == 7), b.Error);

                Environment.SetEnvironmentVariable("CODEX_HOME", t.TempDir("codex-empty"));
                var none = new CodexProvider().Fetch(false, local);
                t.Check("還沒有紀錄：說明原因", none.Meters.Count == 0 && none.Error != null && none.Error.Contains("還沒有用量紀錄"), none.Error);
            });
        }

        static void Live(TestKit t)
        {
            t.Section("Codex 官方 app-server（JSON-RPC，對假伺服器）");
            t.Run("CodexLive", () =>
            {
                var now = DateTime.UtcNow;
                string dir = t.TempDir("codex-live");
                Environment.SetEnvironmentVariable("CODEX_HOME", Path.Combine(dir, "home"));
                string self, prefix;
                TestKit.SelfLaunch(out self, out prefix);
                CodexProvider.ExeOverride = self;
                var live = new AppSettings { CodexLiveMinutes = 5 };

                string single = Path.Combine(dir, "single.json");
                TestKit.WriteFile(single, "{\n \"rateLimits\": {\n  \"primary\": {\"usedPercent\": 25, \"windowDurationMins\": 300, \"resetsAt\": " + TestKit.Unix(now.AddHours(2)) + "},\n" +
                    "  \"secondary\": {\"usedPercent\": 40, \"windowDurationMins\": 10080, \"resetsAt\": " + TestKit.Unix(now.AddDays(3)) + "},\n  \"planType\": \"pro\"\n }\n}");
                CodexProvider.ArgsOverride = prefix + "--fake-codex-app-server \"" + single + "\"";
                var sw = Stopwatch.StartNew();
                var s = new CodexProvider().Fetch(true, live);
                t.Check("即時查詢成功", s.Error == null && s.Source == "Codex 官方 app-server", (s.Error ?? s.Source) + "（" + sw.ElapsedMilliseconds + " ms）");
                t.Check("數字與方案", s.Meters.Count == 2 && s.Meters[0].Used == 25 && s.Meters[1].Used == 40 && s.Plan == "Pro");
                t.Close("重置時間", now.AddHours(2), s.Meters.Count > 0 ? s.Meters[0].ResetsAt : null, TimeSpan.FromSeconds(2));

                // older Codex versions reject params on account/rateLimits/read ("invalid type: map, expected unit")
                CodexProvider.ArgsOverride = prefix + "--fake-codex-app-server \"" + single + "\" --unit-params";
                var old = new CodexProvider().Fetch(true, live);
                t.Check("舊版 Codex（不接受參數）：改用不帶參數的查詢", old.Error == null && old.Source == "Codex 官方 app-server" && old.Meters.Count == 2 && old.Meters[0].Used == 25,
                    old.Error ?? old.Note ?? old.Source);

                string byId = Path.Combine(dir, "byid.json");
                TestKit.WriteFile(byId, "{\"rateLimitsByLimitId\":{\"codex\":{\"limitId\":\"codex\",\"primary\":{\"usedPercent\":10,\"windowDurationMins\":300}," +
                    "\"secondary\":{\"usedPercent\":20,\"windowDurationMins\":10080}},\"codex_bengalfox\":{\"limitId\":\"codex_bengalfox\",\"limitName\":\"GPT-5.3-Codex-Spark\"," +
                    "\"primary\":{\"usedPercent\":70,\"windowDurationMins\":300}}}}");
                CodexProvider.ArgsOverride = prefix + "--fake-codex-app-server \"" + byId + "\"";
                var m = new CodexProvider().Fetch(true, live);
                t.Check("多個模型額度（rateLimitsByLimitId）", m.Meters.Count == 3 && m.Meters.Any(x => x.Key == "codex_bengalfox:300" && x.Used == 70), m.Error);

                string none = Path.Combine(dir, "none.json");
                TestKit.WriteFile(none, "{\"rateLimits\":null}");
                CodexProvider.ArgsOverride = prefix + "--fake-codex-app-server \"" + none + "\"";
                var n = new CodexProvider().Fetch(true, live);
                t.Check("帳號沒有回傳用量：說明原因", n.Meters.Count == 0 && n.Error != null && n.Error.Contains("沒有回傳用量"), n.Error);

                // both sources: the newer one wins; if the live query fails the log is shown with a note
                string home = Path.Combine(dir, "home");
                TestKit.WriteFile(Path.Combine(home, "sessions", "x", "rollout.jsonl"), RateLine(now.AddHours(-1), null, null, 3, now.AddHours(4), 4, now.AddDays(5), null) + "\n");
                CodexProvider.ArgsOverride = prefix + "--fake-codex-app-server \"" + single + "\"";
                var both = new CodexProvider().Fetch(true, live);
                t.Check("本機紀錄較舊：用即時的", both.Source == "Codex 官方 app-server" && both.Meters[0].Used == 25);
                CodexProvider.ExeOverride = Path.Combine(dir, "no-such-codex.exe");
                var fallback = new CodexProvider().Fetch(true, live);
                t.Check("即時查詢失敗：改用本機紀錄並註明", fallback.Source == "Codex 本機紀錄" && fallback.Meters[0].Used == 3 && fallback.Note != null && fallback.Note.Contains("即時查詢失敗"), fallback.Note);
            });
        }
    }
}
