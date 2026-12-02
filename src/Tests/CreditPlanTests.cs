using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;

namespace SentriPet
{
    /// <summary>Codex's reset credits and early resets in the report (#44), Claude's plan (#45), Grok Build's quota (#46).</summary>
    static class CreditPlanTests
    {
        public static void Run(TestKit t)
        {
            ResetCredits(t);
            AnyAi(t);
            ManualCredits(t);
            EarlyReset(t);
            ClaudePlan(t);
            Grok(t);
        }

        static string Credits(int available, params DateTime[] expires)
        {
            var now = DateTime.UtcNow;
            var rows = expires.Select((e, i) => "{\"id\":\"rc_" + i + "\",\"title\":\"Full reset (Weekly + 5 hr)\",\"description\":\"granted\",\"resetType\":\"codexRateLimits\"," +
                                                "\"status\":\"available\",\"grantedAt\":" + TestKit.Unix(e.AddDays(-30)) + ",\"expiresAt\":" + TestKit.Unix(e) + "}");
            return "{\"rateLimits\":{\"primary\":{\"usedPercent\":25,\"windowDurationMins\":300,\"resetsAt\":" + TestKit.Unix(now.AddHours(2)) + "}," +
                   "\"secondary\":{\"usedPercent\":40,\"windowDurationMins\":10080,\"resetsAt\":" + TestKit.Unix(now.AddDays(3)) + "},\"planType\":\"plus\"}," +
                   "\"rateLimitResetCredits\":{\"availableCount\":" + available + ",\"credits\":[" + string.Join(",", rows) + "]}}";
        }

        static void ResetCredits(TestKit t)
        {
            t.Section("Codex 重置券（#44）");
            t.Run("ResetCredits", () =>
            {
                var now = DateTime.UtcNow;
                var parsed = CodexProvider.ParseResetCredits(Json.Parse("{\"availableCount\":3,\"credits\":[" +
                    "{\"title\":\"A\",\"status\":\"available\",\"grantedAt\":" + TestKit.Unix(now.AddDays(-1)) + ",\"expiresAt\":" + TestKit.Unix(now.AddDays(20)) + "}," +
                    "{\"title\":\"B\",\"status\":\"redeemed\",\"grantedAt\":" + TestKit.Unix(now.AddDays(-9)) + ",\"expiresAt\":" + TestKit.Unix(now.AddDays(2)) + "}," +
                    "{\"title\":\"C\",\"status\":\"available\",\"grantedAt\":" + TestKit.Unix(now.AddDays(-5)) + ",\"expiresAt\":" + TestKit.Unix(now.AddDays(5)) + "}]}"), now);
                t.Check("讀到張數與明細：用掉的不算，最早到期的排前面", parsed.Available == 3 && parsed.HasDetails && parsed.Credits.Count == 2 && parsed.Credits[0].Title == "C");
                t.Close("最早到期", now.AddDays(5), parsed.NextExpiry, TimeSpan.FromSeconds(2));
                var countOnly = CodexProvider.ParseResetCredits(Json.Parse("{\"availableCount\":2,\"credits\":null}"), now);
                t.Check("只有張數（沒有要明細）", countOnly.Available == 2 && !countOnly.HasDetails && countOnly.NextExpiry == null && countOnly.Describe() == "重置券 2 張");
                t.Check("沒有這一欄：不知道（不是 0 張）", CodexProvider.ParseResetCredits(null, now) == null);

                // against the fake app-server, which leaves the details out when asked to
                string dir = t.TempDir("codex-credits");
                Environment.SetEnvironmentVariable("CODEX_HOME", Path.Combine(dir, "home"));
                string self, prefix;
                TestKit.SelfLaunch(out self, out prefix);
                CodexProvider.ExeOverride = self;
                var live = new AppSettings { CodexLiveMinutes = 5 };
                string file = Path.Combine(dir, "credits.json");
                var e1 = now.AddDays(11);
                var e2 = now.AddDays(24);
                TestKit.WriteFile(file, Credits(2, e1, e2));
                CodexProvider.ArgsOverride = prefix + "--fake-codex-app-server \"" + file + "\"";
                try
                {
                    var p = new CodexProvider();
                    var s = p.Fetch(true, live);
                    t.Check("第一次查詢：張數與到期日", s.Error == null && s.ResetCredits != null && s.ResetCredits.Available == 2 && s.ResetCredits.Credits.Count == 2,
                            s.Error ?? s.Note);
                    t.Close("最早到期日", e1, s.ResetCredits != null ? s.ResetCredits.NextExpiry : null, TimeSpan.FromSeconds(2));
                    t.Check("卡片上寫著幾張、最早何時到期", s.Note != null && s.Note.Contains("重置券 2 張（最早"), s.Note);
                    var s2 = p.Fetch(true, live);
                    t.Check("之後只問張數：張數沒變，到期日沿用", s2.ResetCredits != null && s2.ResetCredits.Available == 2 && s2.ResetCredits.Credits.Count == 2, s2.Note);

                    // one was spent: the next answer (number only) says 1 — the dates are asked for again the time after
                    TestKit.WriteFile(file, Credits(1, e2));
                    var s3 = p.Fetch(true, live);
                    t.Check("張數變了：先顯示新的張數", s3.ResetCredits != null && s3.ResetCredits.Available == 1 && s3.ResetCredits.Credits.Count == 0 && s3.Note.Contains("重置券 1 張"), s3.Note);
                    var s4 = p.Fetch(true, live);
                    t.Check("……下一次再把到期日問回來", s4.ResetCredits != null && s4.ResetCredits.Credits.Count == 1, s4.Note);
                    t.Close("剩下那張的到期日", e2, s4.ResetCredits != null ? s4.ResetCredits.NextExpiry : null, TimeSpan.FromSeconds(2));

                    TestKit.WriteFile(file, Credits(0));
                    var none = new CodexProvider().Fetch(true, live);
                    t.Check("沒有重置券：卡片上不提", none.ResetCredits != null && none.ResetCredits.Available == 0 && (none.Note == null || !none.Note.Contains("重置券")), none.Note);

                    // the reminder: once when 3 days are left, once in the last day
                    TestKit.WriteFile(file, Credits(1, now.AddHours(60)));
                    var soon = new CodexProvider().Fetch(true, live);
                    var views = new List<ProviderView> { UsageService.MakeView(new StubProvider("codex", "Codex"), soon) };
                    var st = new AppSettings();
                    var first = UseItTracker.ExpiringCredits(st, views, now);
                    t.Check("剩 3 天內：提醒一次", first.Count == 1 && first[0].Item3 == 1);
                    t.Check("……不重複", UseItTracker.ExpiringCredits(st, views, now.AddHours(1)).Count == 0);
                    var last = UseItTracker.ExpiringCredits(st, views, now.AddHours(40));
                    t.Check("剩不到一天：再提醒一次", last.Count == 1 && last[0].Item3 == 2);
                    t.Check("關掉「額度快過期提醒」：都不提醒", UseItTracker.ExpiringCredits(new AppSettings { UseItReminder = false }, views, now.AddHours(40)).Count == 0);
                    string text = Lines.ResetCreditExpiring(views[0], first[0].Item2, 1);
                    t.Contains("提醒的台詞", text, "重置券");

                    // a quota nearly used up: the pet mentions the credits
                    var crit = Lines.Critical(views[0], views[0].Meters[0]);
                    t.Contains("快用完時：提到還有重置券", crit, "1 張重置券");

                    var json = Json.Serialize(UsageExport.Build(views, now), false);
                    t.Check("usage.json：resetCredits", json.Contains("\"resetCredits\":{\"available\":1") && json.Contains("\"nextExpiry\""), json.Length.ToString());
                }
                finally
                {
                    CodexProvider.ExeOverride = null;
                    CodexProvider.ArgsOverride = null;
                }
            });
        }

        /// <summary>Every AI: reset credits wherever its own data mentions them.</summary>
        static void AnyAi(TestKit t)
        {
            t.Section("重置券：各家通用（#44）");
            t.Run("ResetCreditsAnyAi", () =>
            {
                var now = DateTime.UtcNow;
                Func<string, ResetCreditInfo> find = json => ResetCreditInfo.Find(Json.Parse(json), now);
                t.Equal("數字：reset_credits: 2", 2, find("{\"rate_limits\":{\"reset_credits\":2}}").Available);
                var list = find("{\"account\":{\"resetVouchers\":[{\"expires_at\":\"" + TestKit.Iso(now.AddDays(9)) + "\",\"status\":\"available\"},{\"status\":\"used\"},{\"expiry\":\"" + TestKit.Iso(now.AddDays(3)) + "\"}]}}");
                t.Check("清單：用過的不算、到期日照順序", list != null && list.Available == 2 && list.HasDetails && list.Credits[0].ExpiresAt < list.Credits[1].ExpiresAt);
                t.Equal("物件：free_resets: {available: 3}", 3, find("{\"free_resets\":{\"available\":3}}").Available);
                t.Check("沒有這種欄位、或欄位是文字：不知道（null）", find("{\"credits\":{\"balance\":\"0\"},\"quota\":{\"x\":1}}") == null && find("{\"reset_credits\":\"many\"}") == null);
                var round = ResetCreditInfo.FromJson(Json.Parse(Json.Serialize(list.ToJson(), false)));
                t.Check("存起來、讀回來", round.Available == 2 && round.Credits.Count == 2 && round.Credits[0].ExpiresAt.HasValue);
                var gone = new ResetCreditInfo { Available = 2, HasDetails = true };
                gone.Credits.Add(new ResetCredit { ExpiresAt = now.AddHours(-1) });
                gone.Credits.Add(new ResetCredit { ExpiresAt = now.AddDays(1) });
                t.Check("過期的不算", gone.WithoutExpired(now).Available == 1 && gone.WithoutExpired(now).Credits.Count == 1);

                // Claude Code's status line, the day it carries them
                var line = ClaudeStatusLine.Extract(Json.Parse("{\"rate_limits\":{\"five_hour\":{\"used_percentage\":10,\"resets_at\":" + TestKit.Unix(now.AddHours(2)) +
                                                              "},\"reset_credits\":{\"available\":1,\"items\":[{\"expires_at\":\"" + TestKit.Iso(now.AddDays(6)) + "\"}]}}}"), now);
                t.Check("Claude Code 狀態列：讀得到", line != null && line.ResetCredits != null && line.ResetCredits.Available == 1);
                string dir = t.TempDir("credits-anyai");
                string file = Path.Combine(dir, "status.json");
                ClaudeStatusLine.Save(line, file);
                var back = ClaudeStatusLine.Load(file);
                t.Check("……存檔後還在", back != null && back.ResetCredits != null && back.ResetCredits.Credits.Count == 1);

                // other tools' status lines (agy…)
                var tool = ToolStatusLine.Extract(Json.Parse("{\"plan_tier\":\"pro\",\"quota\":{\"gemini-5h\":{\"remaining_fraction\":0.5,\"reset_in_seconds\":3600}},\"reset_credits\":3}"), now);
                t.Check("其他工具的狀態列：讀得到、不被當成額度", tool.ResetCredits != null && tool.ResetCredits.Available == 3 && tool.Buckets.Count == 1);
                ToolStatusLine.Save("x-test", tool, Path.Combine(dir, "x-test.json"));
                var tb = ToolStatusLine.Load("x-test", Path.Combine(dir, "x-test.json"));
                t.Check("……存檔後還在", tb != null && tb.ResetCredits != null && tb.ResetCredits.Available == 3);

                // Grok Build's credits answer
                var g = GrokProvider.Parse("{\"ts\":\"" + TestKit.Iso(now) + "\",\"msg\":\"" + GrokProvider.BillingMessage + "\",\"ctx\":{\"config\":{\"creditUsagePercent\":5," +
                                           "\"currentPeriod\":{\"type\":\"USAGE_PERIOD_TYPE_WEEKLY\",\"end\":\"" + TestKit.Iso(now.AddDays(3)) + "\"},\"resetCredits\":{\"availableCount\":1}},\"subscriptionTier\":\"SuperGrok\"}}");
                var gs = GrokProvider.ToSnapshot(g, now, false);
                t.Check("Grok Build：讀得到、寫在卡片上", gs.ResetCredits != null && gs.ResetCredits.Available == 1 && gs.Note.Contains("重置券 1 張"), gs.Note);

                // a plugin: under a reset-credit key, or where its definition says
                string plugins = Path.Combine(dir, "plugins");
                TestKit.WriteFile(Path.Combine(dir, "a.json"), "{\"meters\":[{\"label\":\"每日\",\"used\":10,\"windowMinutes\":1440}],\"reset_credits\":2}");
                TestKit.WriteFile(Path.Combine(dir, "b.json"), "{\"meters\":[{\"label\":\"每日\",\"used\":10,\"windowMinutes\":1440}],\"perks\":{\"n\":4}}");
                Func<string, string> esc = x => x.Replace("\\", "\\\\");
                TestKit.WriteFile(Path.Combine(plugins, "pa.json"), "{\"source\":{\"type\":\"file\",\"path\":\"" + esc(Path.Combine(dir, "a.json")) + "\"}}");
                TestKit.WriteFile(Path.Combine(plugins, "pb.json"), "{\"source\":{\"type\":\"file\",\"path\":\"" + esc(Path.Combine(dir, "b.json")) + "\"},\"resetCredits\":\"$.perks.n\"}");
                var loaded = CustomProvider.LoadFrom(plugins);
                var pa = loaded.First(p => p.Id == "pa").Fetch(false, new AppSettings());
                var pb = loaded.First(p => p.Id == "pb").Fetch(false, new AppSettings());
                t.Check("JSON 外掛：reset_credits 欄位", pa.ResetCredits != null && pa.ResetCredits.Available == 2, pa.Error);
                t.Check("JSON 外掛：定義裡指定位置（\"resetCredits\": \"$.perks.n\"）", pb.ResetCredits != null && pb.ResetCredits.Available == 4, pb.Error);
            });
        }

        /// <summary>Credits the user enters for an AI that doesn't tell its own.</summary>
        static void ManualCredits(TestKit t)
        {
            t.Section("重置券：手動登記（#44）");
            t.Run("ManualCredits", () =>
            {
                var local = new DateTime(2026, 12, 2, 14, 0, 0, DateTimeKind.Local);
                DateTime? at;
                t.Check("「12/31」：今年 12/31 23:59", ManualResetCredit.TryParseExpiry("12/31", local, out at) && at.HasValue && at.Value.ToLocalTime() == new DateTime(2026, 12, 31, 23, 59, 0));
                t.Check("「1/5」：已經過了，是明年", ManualResetCredit.TryParseExpiry("1/5", local, out at) && at.Value.ToLocalTime().Year == 2027);
                t.Check("「2026-12-20 18:00」", ManualResetCredit.TryParseExpiry("2026-12-20 18:00", local, out at) && at.Value.ToLocalTime() == new DateTime(2026, 12, 20, 18, 0, 0));
                t.Check("留空：不會到期", ManualResetCredit.TryParseExpiry("", local, out at) && at == null);
                t.Check("看不懂、日期不存在、已經過了：不接受",
                        !ManualResetCredit.TryParseExpiry("下週", local, out at) && !ManualResetCredit.TryParseExpiry("2/30", local, out at) && !ManualResetCredit.TryParseExpiry("2026-11-30", local, out at));

                var now = DateTime.UtcNow;
                var s = new AppSettings();
                s.ManualResetCredits.Add(new ManualResetCredit { Provider = "claude", AddedAt = now, ExpiresAt = now.AddDays(20) });
                s.ManualResetCredits.Add(new ManualResetCredit { Provider = "claude", AddedAt = now, ExpiresAt = now.AddDays(5) });
                s.ManualResetCredits.Add(new ManualResetCredit { Provider = "claude", AddedAt = now.AddDays(-40), ExpiresAt = now.AddDays(-1) });
                s.ManualResetCredits.Add(new ManualResetCredit { Provider = "copilot", AddedAt = now });
                var mine = s.ManualCreditsFor("claude", now);
                t.Check("Claude：兩張（過期的不算），標明手動登記", mine != null && mine.Available == 2 && mine.Manual && mine.Describe().Contains("手動登記"), mine != null ? mine.Describe() : "null");
                t.Close("最早到期", now.AddDays(5), mine != null ? mine.NextExpiry : null, TimeSpan.FromSeconds(1));
                t.Check("沒有到期日的也算", s.ManualCreditsFor("copilot", now).Available == 1 && s.ManualCreditsFor("copilot", now).NextExpiry == null);
                t.Check("沒登記的 AI：沒有", s.ManualCreditsFor("codex", now) == null);

                // kept in the settings file
                s.Save();
                var again = AppSettings.Load();
                t.Check("存起來、讀回來", again.ManualResetCredits.Count(c => c.Provider == "claude") == 3 && again.ManualResetCredits.Any(c => c.Provider == "copilot" && c.ExpiresAt == null));

                // an early reset of Claude's week uses the one that expires first
                var b = now.AddDays(-1);
                var h = new UsageHistory(null);
                Func<double, DateTime, List<ProviderView>> week = (used, resets) =>
                {
                    var snap = new Snapshot { ObservedAt = b };
                    snap.Meters.Add(new Meter { Key = "sd", Label = L.T("每週"), Used = used, ResetsAt = resets, ResetApprox = true, WindowMinutes = 10080 });
                    snap.SetResetCredits(s.ManualCreditsFor("claude", now));
                    return new List<ProviderView> { UsageService.MakeView(new StubProvider("claude", "Claude"), snap) };
                };
                for (int i = 0; i <= 3; i++) h.Observe(week(45, b.AddDays(3)), s, b.AddMinutes(10 * i));
                var ended = h.Observe(week(0, b.AddDays(3)), s, b.AddMinutes(40));
                t.Check("估算的重置時間沒動、數字歸零：提前重置，用掉一張手動登記的", ended.Count == 1 && ended[0].Early && ended[0].ResetCredit);
                t.Check("……扣掉的是最早到期的那張", s.ManualCreditsFor("claude", now).Available == 1 && s.ManualCreditsFor("claude", now).NextExpiry > now.AddDays(19));
                t.Check("卡片上的說明", week(0, b.AddDays(3))[0].Snap.Note.Contains("重置券 1 張（手動登記"));
            });
        }

        static List<ProviderView> Week(double used, DateTime resets, int? credits)
        {
            var snap = new Snapshot { ObservedAt = DateTime.UtcNow };
            snap.Meters.Add(new Meter { Key = "codex:10080", Label = L.T("每週"), Used = used, ResetsAt = resets, WindowMinutes = 10080 });
            if (credits.HasValue) snap.ResetCredits = new ResetCreditInfo { Available = credits.Value };
            return new List<ProviderView> { UsageService.MakeView(new StubProvider("codex", "Codex"), snap) };
        }

        static void EarlyReset(TestKit t)
        {
            t.Section("報表：提前重置與重置券（#44）");
            t.Run("EarlyReset", () =>
            {
                var s = new AppSettings();
                var b = new DateTime(2026, 11, 20, 3, 0, 0, DateTimeKind.Utc);
                var reset = b.AddDays(3);
                string dir = t.TempDir("early-reset");
                string file = Path.Combine(dir, "report.json");
                var h = new UsageHistory(file);
                for (int i = 0; i <= 6; i++) h.Observe(Week(60 + i, reset, 2), s, b.AddMinutes(10 * i));
                // a reset credit spent 70 minutes in: nothing used, the week starts over, one credit fewer
                var spentAt = b.AddMinutes(70);
                var ended = h.Observe(Week(0, spentAt.AddDays(7), 1), s, b.AddMinutes(75));
                t.Check("提前重置：記成一筆，標明用了重置券", ended.Count == 1 && ended[0].Early && ended[0].ResetCredit && ended[0].Used == 66,
                        ended.Count == 0 ? "沒有" : ended[0].Used + "% early=" + ended[0].Early + " credit=" + ended[0].ResetCredit);
                t.Close("結束時間是重置的那一刻（不是原本的週四）", spentAt, ended.Count > 0 ? ended[0].EndedAt : (DateTime?)null, TimeSpan.FromSeconds(1));
                t.Contains("總結的台詞", ended.Count > 0 ? Lines.WindowSummary(ended[0]) : "", "重置券");
                var again = new UsageHistory(file);
                t.Check("存起來、讀回來", again.Results.Count == 1 && again.Results[0].Early && again.Results[0].ResetCredit);

                // the AI reset everyone's limits (no credit spent)
                var h2 = new UsageHistory(null);
                for (int i = 0; i <= 3; i++) h2.Observe(Week(40, reset, 2), s, b.AddMinutes(10 * i));
                var global = h2.Observe(Week(0, reset.AddHours(5), 2), s, b.AddMinutes(40));
                t.Check("官方全面重置：提前重置，沒有用重置券", global.Count == 1 && global[0].Early && !global[0].ResetCredit);

                // an estimated reset time that wanders a little, and a credit that just expires: nothing ends
                var h3 = new UsageHistory(null);
                for (int i = 0; i <= 3; i++) h3.Observe(Week(40, reset, 2), s, b.AddMinutes(10 * i));
                t.Check("重置時間只挪了一點、重置券過期：不算重置", h3.Observe(Week(41, reset.AddMinutes(40), 1), s, b.AddMinutes(40)).Count == 0);
                var normal = h3.Observe(Week(0, reset.AddDays(7), 1), s, reset.AddMinutes(5));
                t.Check("照時間重置：不是提前", normal.Count == 1 && !normal[0].Early && !normal[0].ResetCredit && normal[0].EndedAt == reset.AddMinutes(40));
            });
        }

        static void ClaudePlan(TestKit t)
        {
            t.Section("Claude 的方案（#45）");
            t.Run("ClaudePlan", () =>
            {
                t.Equal("Max 5x", "Max 5x", ClaudeProvider.PlanName("claude_max", "default_claude_max_5x"));
                t.Equal("Max 20x", "Max 20x", ClaudeProvider.PlanName("claude_max", "default_claude_max_20x"));
                t.Equal("Pro", "Pro", ClaudeProvider.PlanName("claude_pro", null));
                t.Equal("Team", "Team", ClaudeProvider.PlanName("claude_team", "default_claude_team"));
                t.Check("不認得的：不顯示", ClaudeProvider.PlanName("something", "x") == null && ClaudeProvider.PlanName(null, null) == null);

                string root = t.TempDir("claude-plan-config");
                string cfg = Path.Combine(root, ".claude.json");
                TestKit.WriteFile(cfg, "{\"numStartups\":12,\"projects\":{\"D:/w\":{\"note\":\"{\\\"oauthAccount\\\":1}\"}},\"oauthAccount\":{\"accountUuid\":\"u\",\"emailAddress\":\"someone@example.com\"," +
                                       "\"organizationType\":\"claude_max\",\"organizationRateLimitTier\":\"default_claude_max_5x\",\"displayName\":\"Someone\"},\"tipsHistory\":{}}");
                ClaudeProvider.ForgetPlans();
                t.Equal("從 .claude.json 讀方案", "Max 5x", ClaudeProvider.PlanOf(cfg));
                t.Check("沒有 oauthAccount（用 API 金鑰）：不顯示", ClaudeProvider.PlanOf(Path.Combine(root, "missing.json")) == null);

                // the terminal's account and the desktop app's (#36): the file is the terminal's
                string old = Environment.GetEnvironmentVariable("CLAUDE_CONFIG_DIR");
                try
                {
                    Environment.SetEnvironmentVariable("CLAUDE_CONFIG_DIR", root);
                    t.Equal("CLAUDE_CONFIG_DIR 底下的 .claude.json", cfg, ClaudeProvider.ConfigJson());
                    string history = Path.Combine(root, "plan-usage-history.json");
                    ClaudeProvider.HistoryOverride = history;
                    ClaudeStatusLine.FileOverride = Path.Combine(root, "sentripet-status.json");
                    TestKit.WriteFile(history, "{\"version\":1,\"samples\":[{\"t\":" + Json.ToUnixMs(DateTime.UtcNow.AddHours(-1)) + ",\"u\":{\"fh\":10,\"sd\":20}}]}");
                    ClaudeStatusLine.Save(new ClaudeStatusLine.Data
                    {
                        ObservedAt = DateTime.UtcNow.AddMinutes(-5),
                        FiveHour = new ClaudeStatusLine.Window { Used = 30, ResetsAt = DateTime.UtcNow.AddHours(2) },
                        SevenDay = new ClaudeStatusLine.Window { Used = 40, ResetsAt = DateTime.UtcNow.AddDays(2) },
                    });
                    var split = new AppSettings { ClaudeStatusBridge = true, ClaudeCliSeparate = true };
                    var cli = ClaudeProvider.ForCli().Fetch(false, split);
                    t.Equal("Claude CLI（終端機帳號）：Max 5x", "Max 5x", cli.Plan);
                    var desk = new ClaudeProvider().Fetch(false, split);
                    t.Check("分開時，桌面版帳號不套用終端機的方案", desk.Error == null && desk.Plan == null, desk.Error ?? desk.Plan);
                    var one = new ClaudeProvider().Fetch(false, new AppSettings());
                    t.Equal("同一個帳號：桌面版也顯示", "Max 5x", one.Plan);
                }
                finally
                {
                    Environment.SetEnvironmentVariable("CLAUDE_CONFIG_DIR", old);
                    ClaudeProvider.HistoryOverride = null;
                    ClaudeStatusLine.FileOverride = null;
                    ClaudeProvider.ForgetPlans();
                }
            });
        }

        static string BillingLine(DateTime at, double pct, string type, DateTime start, DateTime end, string tier, long prepaid)
        {
            return "{\"ts\":\"" + TestKit.Iso(at) + "\",\"src\":\"shell\",\"pid\":4242,\"ver\":\"0.2.112\",\"lvl\":\"info\",\"msg\":\"" + GrokProvider.BillingMessage + "\"," +
                   "\"ctx\":{\"config\":{\"creditUsagePercent\":" + pct.ToString(System.Globalization.CultureInfo.InvariantCulture) + "," +
                   "\"currentPeriod\":{\"type\":\"" + type + "\",\"start\":\"" + TestKit.Iso(start) + "\",\"end\":\"" + TestKit.Iso(end) + "\"}," +
                   "\"prepaidBalance\":{\"val\":" + prepaid + "},\"isUnifiedBillingUser\":true,\"historyLen\":3},\"onDemandEnabled\":false,\"subscriptionTier\":\"" + tier + "\"}}";
        }

        static void Grok(TestKit t)
        {
            t.Section("Grok Build（讀它自己的記錄檔，#46）");
            t.Run("Grok", () =>
            {
                var now = DateTime.UtcNow;
                var start = now.AddDays(-2);
                var end = now.AddDays(5);
                var r = GrokProvider.Parse(BillingLine(now.AddMinutes(-3), 37.5, "USAGE_PERIOD_TYPE_WEEKLY", start, end, "SuperGrok Heavy", 1250));
                var s = GrokProvider.ToSnapshot(r, now, false);
                var m = s.Meters.FirstOrDefault();
                t.Check("每週額度：用了 37.5%、重置時間是這一期的結束", m != null && m.Used == 37.5 && m.WindowMinutes == 10080 && m.Label == "每週" && m.ResetsAt == r.End);
                t.Check("方案與預付點數", s.Plan == "SuperGrok Heavy" && s.Note.Contains("$12.50"), s.Plan + " / " + s.Note);
                t.Check("其他記錄不算", GrokProvider.Parse("{\"ts\":\"" + TestKit.Iso(now) + "\",\"lvl\":\"info\",\"msg\":\"billing: upstream error\",\"ctx\":{\"status\":500}}") == null);
                var legacy = GrokProvider.Parse("{\"ts\":\"" + TestKit.Iso(now) + "\",\"lvl\":\"info\",\"msg\":\"" + GrokProvider.BillingMessage + "\",\"ctx\":{\"config\":{" +
                                                "\"monthlyLimit\":{\"val\":2000},\"used\":{\"val\":500},\"billingPeriodStart\":\"" + TestKit.Iso(now.AddDays(-10)) + "\",\"billingPeriodEnd\":\"" + TestKit.Iso(now.AddDays(20)) + "\"}}}");
                var ls = GrokProvider.ToSnapshot(legacy, now, false);
                t.Check("舊格式：用掉的點數 ÷ 每月額度、從起訖看出是每月", ls.Meters[0].Used == 25 && ls.Meters[0].WindowMinutes == 43200);
                var ended = GrokProvider.ToSnapshot(GrokProvider.Parse(BillingLine(now.AddDays(-8), 80, "USAGE_PERIOD_TYPE_WEEKLY", now.AddDays(-10), now.AddDays(-3), "SuperGrok", 0)), now, false);
                t.Check("那一期已經結束：歸零、下一期", ended.Meters[0].Used == 0 && ended.Meters[0].WasReset && ended.Meters[0].ResetsAt > now);

                // the log: the newest credits line, also from far back in a big file
                string home = t.TempDir("grok-home");
                GrokProvider.HomeOverride = home;
                try
                {
                    var p = new GrokProvider();
                    t.Check("沒有記錄檔：說明怎麼讓它出現", p.Fetch(false, new AppSettings()).Error != null);
                    t.Check("偵測：Grok 的資料夾", p.Detect().Installed);
                    var sb = new StringBuilder();
                    sb.Append(BillingLine(now.AddHours(-5), 10, "USAGE_PERIOD_TYPE_WEEKLY", start, end, "SuperGrok", 0)).Append('\n');
                    sb.Append(BillingLine(now.AddHours(-1), 42, "USAGE_PERIOD_TYPE_WEEKLY", start, end, "SuperGrok", 0)).Append('\n');
                    string filler = "{\"ts\":\"" + TestKit.Iso(now) + "\",\"src\":\"grok-pager\",\"lvl\":\"debug\",\"msg\":\"render\",\"ctx\":{\"pad\":\"" + new string('x', 900) + "\"}}";
                    for (int i = 0; i < 700; i++) sb.Append(filler).Append('\n');   // ≈ 650 KB after the newest credits line
                    TestKit.WriteFile(GrokProvider.LogFile, sb.ToString());
                    var got = p.Fetch(false, new AppSettings());
                    t.Check("最新的一筆（在 650 KB 的其他記錄前面）", got.Error == null && got.Meters.Count == 1 && got.Meters[0].Used == 42 && got.Source == "Grok Build 記錄檔",
                            got.Error ?? got.Meters.FirstOrDefault()?.Used.ToString());
                    File.AppendAllText(GrokProvider.LogFile, BillingLine(now, 55, "USAGE_PERIOD_TYPE_WEEKLY", start, end, "SuperGrok", 0) + "\n");
                    t.Check("檔案變了：讀到新的", p.Fetch(false, new AppSettings()).Meters[0].Used == 55);
                    t.Check("排在內建的 AI 裡", ProviderRegistry.CreateAll().Any(x => x.Id == "grok"));
                    p.Dispose();
                }
                finally { GrokProvider.HomeOverride = null; }
            });
        }
    }
}
