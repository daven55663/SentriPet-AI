using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace SentriPet
{
    /// <summary>The list of AI tools as data, refreshed from GitHub, and other tools' status lines — agy first (#41, #42).</summary>
    static class ToolStatusLineTests
    {
        // what a status line of agy could look like: quota buckets beside the context window and the cost
        const string Sample = "{\"conversation_title\":\"secret plans\",\"cwd\":\"C:/work\",\"model\":{\"display_name\":\"Gemini 4 Carbon (High)\"}," +
                              "\"context_window\":{\"used_percentage\":40,\"remaining_fraction\":0.6},\"cost\":{\"total_usd\":0.12}," +
                              "\"quota\":{\"buckets\":[{\"label\":\"Gemini Pro\",\"remaining_fraction\":0.8,\"reset_time\":\"2026-12-02T15:00:00Z\"}," +
                              "{\"model\":\"claude_opus\",\"remaining_fraction\":0.25,\"reset_in_seconds\":3600},{\"label\":\"Weekly\",\"used_percentage\":30,\"reset_in_seconds\":432000}]}}";

        // the shape agy 2026-12 really sends (values made up): quota buckets by name, an unused one with a 1970 reset
        const string Real = "{\"plan_tier\":\"pro\",\"email\":\"someone@example.com\",\"cwd\":\"D:/x\",\"context_window\":{\"used_percentage\":3,\"remaining_percentage\":97}," +
                            "\"quota\":{\"gemini-5h\":{\"remaining_fraction\":0.9799,\"reset_in_seconds\":15300,\"reset_time\":\"2026-12-02T08:22:01Z\"}," +
                            "\"gemini-weekly\":{\"remaining_fraction\":0.98,\"reset_in_seconds\":602100,\"reset_time\":\"2026-12-09T03:22:01Z\"}," +
                            "\"3p-5h\":{\"remaining_fraction\":1,\"reset_in_seconds\":0,\"reset_time\":\"1970-01-01T00:00:00Z\"}," +
                            "\"3p-weekly\":{\"remaining_fraction\":1,\"reset_in_seconds\":0,\"reset_time\":\"1970-01-01T00:00:00Z\"}}}";

        public static void Run(TestKit t)
        {
            t.Section("認得的 AI 清單（資料、可從 GitHub 更新，#42）");
            t.Run("CatalogData", () =>
            {
                var problems = new List<string>();
                string updated;
                string embedded;
                using (var s = typeof(Catalog).Assembly.GetManifestResourceStream("SentriPet.catalog.json"))
                using (var r = new StreamReader(s, Encoding.UTF8)) embedded = r.ReadToEnd();
                var list = Catalog.Parse(embedded, problems, out updated);
                t.Check("程式內附的清單讀得懂，每一項都符合規則", list != null && list.Count >= 15 && problems.Count == 0, string.Join(" | ", problems));
                t.Check("清單有發佈日期", updated != null && updated.Length == 10);
                var agy = list.First(e => e.Id == "agy");
                t.Check("agy 有狀態列設定：在 ~/.gemini/antigravity-cli/settings.json，保留 agy 自己的狀態列", agy.StatusLine != null &&
                        agy.StatusLine.Settings == "~/.gemini/antigravity-cli/settings.json" && Equals(agy.StatusLine.Extra["stack_with_default"], true));
                t.Check("agy 用 agy 指令和它的資料夾偵測", agy.Commands.Contains("agy") && agy.Paths.Any(p => p.Contains("antigravity-cli")));

                Func<string, string> one = entry => "{\"format\":1,\"updated\":\"2030-01-01\",\"entries\":[" + entry + "]}";
                Func<string, bool> accepted = entry => { var p = new List<string>(); string u; var l = Catalog.Parse(one(entry), p, out u); return l != null && l.Count == 1; };
                t.Check("正常的一項：接受", accepted("{\"id\":\"newai\",\"name\":\"New AI\",\"commands\":[\"newai\"]}"));
                t.Check("id 不合規則：拒絕", !accepted("{\"id\":\"New AI\",\"name\":\"x\",\"commands\":[\"x\"]}"));
                t.Check("指令名稱帶空白或符號（不能拿來執行東西）：拒絕", !accepted("{\"id\":\"x\",\"name\":\"x\",\"commands\":[\"rm -rf /\"]}") && !accepted("{\"id\":\"x\",\"name\":\"x\",\"commands\":[\"a;b\"]}"));
                t.Check("資料夾不在家目錄或程式資料夾下、或有 ..：拒絕", !accepted("{\"id\":\"x\",\"name\":\"x\",\"paths\":[\"C:/Windows\"]}") && !accepted("{\"id\":\"x\",\"name\":\"x\",\"paths\":[\"~/../x\"]}"));
                t.Check("什麼都沒有可以偵測：拒絕", !accepted("{\"id\":\"x\",\"name\":\"x\"}"));
                t.Check("狀態列的設定檔不在家目錄下：拒絕", !accepted("{\"id\":\"x\",\"name\":\"x\",\"commands\":[\"x\"],\"statusLine\":{\"settings\":\"C:/x/settings.json\"}}"));
                t.Check("狀態列的設定檔不是 .json：拒絕", !accepted("{\"id\":\"x\",\"name\":\"x\",\"commands\":[\"x\"],\"statusLine\":{\"settings\":\"~/.x/run.cmd\"}}"));
                t.Check("額外選項不能換掉指令：拒絕", !accepted("{\"id\":\"x\",\"name\":\"x\",\"commands\":[\"x\"],\"statusLine\":{\"settings\":\"~/.x/s.json\",\"extra\":{\"command\":\"calc\"}}}"));
                t.Check("需要更新版本的項目：先略過", !accepted("{\"id\":\"x\",\"name\":\"x\",\"commands\":[\"x\"],\"minApp\":\"99.0.0\"}"));
                var bad = new List<string>();
                string bu;
                t.Check("不支援的格式版本：整份不用", Catalog.Parse("{\"format\":9,\"updated\":\"2030-01-01\",\"entries\":[]}", bad, out bu) == null);
                t.Check("不是 JSON：不用", Catalog.Parse("<html>", bad, out bu) == null);

                var under = new List<CatalogEntry> { new CatalogEntry { Id = "a", NameText = "A" }, new CatalogEntry { Id = "b", NameText = "B" } };
                var over = new List<CatalogEntry> { new CatalogEntry { Id = "b", NameText = "B2" }, new CatalogEntry { Id = "c", NameText = "C" } };
                var merged = Catalog.Merge(under, over);
                t.Equal("GitHub 的清單：同 id 取代、新的加在後面、順序照原本", "A,B2,C", string.Join(",", merged.Select(e => e.Name)));
                t.Equal("名稱可以每種語言各一", "Gemini 桌面版", list.First(e => e.Id == "gemini-desktop").Name);
            });

            t.Run("CatalogRefresh", () =>
            {
                string dir = t.TempDir("catalog");
                string old = AppPaths.DataDirOverride;
                AppPaths.DataDirOverride = dir;
                try
                {
                    Catalog.Load();
                    string builtIn = Catalog.Updated;
                    int count = Catalog.Entries.Count;
                    using (var server = new FakeHttpServer(0))
                    {
                        string url = "http://127.0.0.1:" + server.Port;
                        server.Route("/same", 200, "{\"format\":1,\"updated\":\"" + builtIn + "\",\"entries\":[{\"id\":\"zzz\",\"name\":\"Z\",\"commands\":[\"zzz\"]}]}");
                        server.Route("/newer", 200, "{\"format\":1,\"updated\":\"2099-01-01\",\"entries\":[{\"id\":\"newai\",\"name\":\"New AI\",\"commands\":[\"newai\"]},{\"id\":\"bad id\",\"name\":\"x\",\"commands\":[\"x\"]}]}");
                        t.Check("GitHub 上的清單沒有比較新：不換", !Catalog.Refresh(url + "/same") && !File.Exists(Catalog.CacheFile) && !Catalog.Entries.Any(e => e.Id == "zzz"));
                        t.Check("比較新：存起來並換上，新的 AI 認得了、內建的還在", Catalog.Refresh(url + "/newer") && File.Exists(Catalog.CacheFile) &&
                                Catalog.Entries.Any(e => e.Id == "newai") && Catalog.Entries.Count == count + 1 && Catalog.FromGitHub && Catalog.Updated == "2099-01-01");
                        t.Check("清單裡不合規則的項目被略過", !Catalog.Entries.Any(e => e.Id == "bad id"));
                        Catalog.Load();
                        t.Check("下次啟動：用存下來的清單", Catalog.Entries.Any(e => e.Id == "newai"));
                        var ua = server.Requests.FirstOrDefault(q => q.StartsWith("GET /newer"));
                        t.Check("只是下載一個公開檔案：不帶 Cookie 或帳號", ua != null && !ua.Contains("Cookie") && !ua.Contains("Authorization"));
                    }
                }
                finally
                {
                    AppPaths.DataDirOverride = old;
                    Catalog.Load();
                }
                t.Check("清回內建清單", !Catalog.Entries.Any(e => e.Id == "newai"));
            });

            t.Section("其他工具的狀態列（agy，#41、#42）");
            t.Run("ToolStatusLineExtract", () =>
            {
                var now = new DateTime(2026, 12, 2, 12, 0, 0, DateTimeKind.Utc);
                var d = ToolStatusLine.Extract(Json.Parse(Sample), now);
                t.Equal("找到三個額度（不含上下文視窗）", 3, d.Buckets.Count);
                t.Equal("固定的順序：依名稱、短的視窗在前（大數字不會跳來跳去）", "weekly,claude-opus,gemini-pro", string.Join(",", d.Buckets.Select(b => b.Key)));
                var opus = d.Buckets.First(b => b.Key == "claude-opus");
                t.Check("用模型名稱當名字、重置時間 = 現在 + reset_in_seconds", opus.Label == "Claude Opus" && Math.Abs(opus.Remaining - 25) < 0.01 && opus.ResetsAt == now.AddHours(1) && opus.WindowMinutes == 300,
                        opus.Label + " " + opus.Remaining + " " + opus.ResetsAt);
                var pro = d.Buckets.First(b => b.Key == "gemini-pro");
                t.Check("remaining_fraction 0.8 = 剩 80%，reset_time 直接用", Math.Abs(pro.Remaining - 80) < 0.01 && pro.ResetsAt == new DateTime(2026, 12, 2, 15, 0, 0, DateTimeKind.Utc));
                var week = d.Buckets.First(b => b.Key == "weekly");
                t.Check("額度清單裡的 used_percentage 也算（剩 70%），5 天後重置猜成每週額度", Math.Abs(week.Remaining - 70) < 0.01 && week.WindowMinutes == 10080);
                t.Check("只存欄位名稱，不存內容（對話標題、路徑）", d.Shape.Contains("conversation_title:text") && d.Shape.Contains("quota.buckets[].remaining_fraction:number") &&
                        !d.Shape.Any(x => x.Contains("secret") || x.Contains("C:/work")));
                t.Equal("沒有額度的狀態資料：沒有額度", 0, ToolStatusLine.Extract(Json.Parse("{\"context_window\":{\"used_percentage\":10},\"model\":{\"id\":\"x\"}}"), now).Buckets.Count);
                t.Equal("視窗長度：一天內重置猜成每日額度", 1440, ToolStatusLine.GuessWindow(TimeSpan.FromHours(20)));
                t.Equal("簡稱：Gemini 4 Pro → G4", "G4", StatusLineProvider.Short("Gemini 4 Pro"));

                // agy's real format
                var real = ToolStatusLine.Extract(Json.Parse(Real), now);
                t.Equal("agy 實際的格式：四個額度，Gemini 在前、第三方模型在後，短的視窗在前", "gemini-5h,gemini-weekly,3p-5h,3p-weekly", string.Join(",", real.Buckets.Select(b => b.Key)));
                var again = ToolStatusLine.Extract(Json.Parse("{\"quota\":{\"3p-weekly\":{\"remaining_fraction\":1},\"gemini-weekly\":{\"remaining_fraction\":0.5},\"3p-5h\":{\"remaining_fraction\":1},\"gemini-5h\":{\"remaining_fraction\":0.4}}}"), now);
                t.Equal("agy 每次送來的順序不同：排出來一樣", "gemini-5h,gemini-weekly,3p-5h,3p-weekly", string.Join(",", again.Buckets.Select(b => b.Key)));
                t.Check("Gemini 5 小時：剩 98%，重置時間照 agy", Math.Abs(real.Buckets[0].Remaining - 97.99) < 0.01 && real.Buckets[0].ResetsAt == new DateTime(2026, 12, 2, 8, 22, 1, DateTimeKind.Utc) && real.Buckets[0].WindowMinutes == 300);
                var unused = real.Buckets.First(b => b.Key == "3p-weekly");
                t.Check("還沒開始的額度（重置時間 1970）：沒有重置時間，視窗長度從名稱看出是每週", unused.ResetsAt == null && unused.WindowMinutes == 10080 && unused.Remaining == 100);
                t.Equal("方案", "pro", real.Plan);
                t.Equal("名稱照介面語言：gemini-5h", "Gemini 5 小時", ToolStatusLine.Describe("gemini-5h", "Gemini 5h"));
                t.Equal("名稱照介面語言：3p-weekly", "第三方模型 每週", ToolStatusLine.Describe("3p-weekly", "3p Weekly"));
                t.Equal("沒有視窗字樣的名稱照原樣", "Claude Opus", ToolStatusLine.Describe("claude-opus", "Claude Opus"));
                t.Check("小牌子上的簡稱：G5h、3P週", ToolStatusLine.ShortFor("gemini-5h", 300) == "G5h" && ToolStatusLine.ShortFor("3p-weekly", 10080) == "3P週");
                t.Check("電子郵件、路徑只留欄位名稱", real.Shape.Contains("email:text") && !real.Shape.Any(x => x.Contains("someone") || x.Contains("D:/x")));
            });

            t.Run("ToolStatusLineRun", () =>
            {
                string dir = t.TempDir("tool-statusline");
                ToolStatusLine.DirOverride = dir;
                try
                {
                    var s = new AppSettings();
                    var output = new StringWriter();
                    ToolStatusLine.Run("agy", new StringReader(Sample), output, s, new DateTime(2026, 12, 2, 12, 0, 0, DateTimeKind.Utc));
                    var saved = ToolStatusLine.Load("agy");
                    t.Check("agy 執行狀態列指令：額度存起來", saved != null && saved.Buckets.Count == 3 && saved.At == new DateTime(2026, 12, 2, 12, 0, 0, DateTimeKind.Utc));
                    string file = File.ReadAllText(ToolStatusLine.DataFile("agy"));
                    t.Check("存的檔案裡沒有對話標題、路徑或費用", !file.Contains("secret plans") && !file.Contains("C:/work") && !file.Contains("0.12"));
                    t.Contains("沒有自己的狀態列：印一行簡短的額度", output.ToString(), "Claude Opus 25%");
                    s.ToolStatusLines["agy"] = new ToolBridge { On = true, Chain = "{\"type\":\"command\",\"command\":\"echo mine\"}" };
                    output = new StringWriter();
                    ToolStatusLine.Run("agy", new StringReader(Sample), output, s, DateTime.UtcNow);
                    t.Contains("原本有自己的狀態列：照常顯示它的輸出", output.ToString(), "mine");
                    output = new StringWriter();
                    ToolStatusLine.Run("../x", new StringReader(Sample), output, s, DateTime.UtcNow);
                    t.Check("工具名稱不合規則：什麼都不存", !File.Exists(Path.Combine(dir, "../x.json")) && !Directory.GetFiles(dir).Any(f => f.Contains("x.json")));
                    output = new StringWriter();
                    ToolStatusLine.Run("agy", new StringReader("not json"), output, new AppSettings(), DateTime.UtcNow);
                    t.Equal("輸入看不懂：只印名字，不會出錯", AppInfo.Name, output.ToString());
                }
                finally { ToolStatusLine.DirOverride = null; }
            });

            t.Run("ToolStatusLineConnect", () =>
            {
                string home = t.TempDir("tool-home");
                string dir = t.TempDir("tool-data");
                ToolStatusLine.HomeOverride = home;
                ToolStatusLine.DirOverride = dir;
                try
                {
                    var agy = Catalog.Entries.First(e => e.Id == "agy");
                    string settings = ToolStatusLine.SettingsFile(agy.StatusLine);
                    t.Check("設定檔位置在家目錄的 .gemini/antigravity-cli 下", settings.StartsWith(home) && settings.EndsWith("settings.json") && settings.Contains("antigravity-cli"));
                    Directory.CreateDirectory(Path.GetDirectoryName(settings));
                    File.WriteAllText(settings, "\uFEFF{\n  \"colorScheme\": \"dark\",\n  \"model\": \"Gemini 4 Carbon (High)\"\n}");
                    var s = new AppSettings();
                    string exe = @"C:\Users\x\AppData\Local\Programs\SentriPet\SentriPet.exe";
                    ToolStatusLine.Connect(s, agy, exe);
                    var root = Json.Obj(Json.Parse(File.ReadAllText(settings)));
                    var line = Json.Obj(Json.Get(root, "statusLine"));
                    t.Equal("接上：agy 執行 SentriPet --statusline --tool agy", exe + " --statusline --tool agy", Json.Str(Json.Get(line, "command")));
                    t.Check("type 是 command，並保留 agy 預設的狀態列（stack_with_default）", Json.Str(Json.Get(line, "type")) == "command" && Json.Bool(Json.Get(line, "stack_with_default")) == true);
                    t.Check("agy 其他設定不動、先備份原檔（含 BOM 也讀得懂）", Json.Str(Json.Get(root, "colorScheme")) == "dark" && File.Exists(settings + ".sentripet-backup"));
                    t.Check("記下已接上", s.ToolStatusLines["agy"].On && s.ToolStatusLines["agy"].Chain == null && ToolStatusLine.IsConnected(agy));
                    ToolStatusLine.Disconnect(s, agy);
                    root = Json.Obj(Json.Parse(File.ReadAllText(settings)));
                    t.Check("關掉：狀態列設定移除，其他設定還在", Json.Get(root, "statusLine") == null && Json.Str(Json.Get(root, "colorScheme")) == "dark" && !s.ToolStatusLines.ContainsKey("agy"));

                    // the user had a status line of their own
                    root["statusLine"] = new Dictionary<string, object> { { "type", "command" }, { "command", "my-line.cmd" }, { "padding", 1 } };
                    File.WriteAllText(settings, Json.Serialize(root, true));
                    ToolStatusLine.Connect(s, agy, exe);
                    line = Json.Obj(Json.Get(Json.Obj(Json.Parse(File.ReadAllText(settings))), "statusLine"));
                    t.Check("原本有自己的狀態列：記下來、其他選項保留", s.ToolStatusLines["agy"].Chain.Contains("my-line.cmd") && Json.Num(Json.Get(line, "padding")) == 1 && ToolStatusLine.IsOurs(Json.Str(Json.Get(line, "command"))));
                    string moved = @"D:\Apps\Sentri Pet\SentriPet.exe";
                    ToolStatusLine.Repair(s, moved);
                    line = Json.Obj(Json.Get(Json.Obj(Json.Parse(File.ReadAllText(settings))), "statusLine"));
                    string movedCmd = Json.Str(Json.Get(line, "command"));
                    t.Check("程式搬家：指令跟著改（路徑有空白就加引號）", movedCmd.Contains(moved) && (!Os.Windows || movedCmd == "\"" + moved + "\" --statusline --tool agy"), movedCmd);
                    ToolStatusLine.Disconnect(s, agy);
                    line = Json.Obj(Json.Get(Json.Obj(Json.Parse(File.ReadAllText(settings))), "statusLine"));
                    t.Equal("關掉：換回原本的狀態列", "my-line.cmd", Json.Str(Json.Get(line, "command")));
                    ToolStatusLine.Connect(s, agy, exe);
                    root = Json.Obj(Json.Parse(File.ReadAllText(settings)));
                    root.Remove("statusLine");
                    File.WriteAllText(settings, Json.Serialize(root, true));
                    ToolStatusLine.Repair(s, exe);
                    t.Check("使用者在 agy 裡拿掉狀態列：下次啟動記成沒接上", !s.ToolStatusLines.ContainsKey("agy"));
                    File.WriteAllText(settings, "{ not json");
                    bool threw = false;
                    try { ToolStatusLine.Connect(s, agy, exe); } catch (InvalidDataException) { threw = true; }
                    t.Check("設定檔看不懂：不修改", threw && File.ReadAllText(settings) == "{ not json");

                    // the pet
                    var p = new StatusLineProvider(agy);
                    var none = new AppSettings();
                    t.Check("沒接上：桌寵先不出現", p.Fetch(false, none).Offline);
                    none.ToolStatusLines["agy"] = new ToolBridge { On = true };
                    var waiting = p.Fetch(false, none);
                    t.Check("接上但還沒用過 agy：說明要用一次", !waiting.Offline && waiting.Error != null && waiting.Error.Contains("agy"));
                    var now = DateTime.UtcNow;
                    var data = ToolStatusLine.Extract(Json.Parse(Sample), now);
                    data.Buckets.First(b => b.Key == "gemini-pro").ResetsAt = now.AddMinutes(-1);
                    ToolStatusLine.Save("agy", data);
                    var snap = p.Fetch(false, none);
                    var opus = snap.Meters.First(m => m.Key == "claude-opus");
                    t.Check("有資料：每個額度一個數字（用掉 = 100 − 剩下）", snap.Error == null && snap.Meters.Count == 3 && Math.Abs(opus.Used - 75) < 0.01 && snap.Source.Contains("agy"));
                    ToolStatusLine.Save("agy", ToolStatusLine.Extract(Json.Parse(Real), DateTime.UtcNow));
                    var realSnap = p.Fetch(false, none);
                    t.Equal("agy 的桌寵：名稱照介面語言", "Gemini 5 小時,Gemini 每週,第三方模型 5 小時,第三方模型 每週", string.Join(",", realSnap.Meters.Select(m => m.Label)));
                    t.Check("方案顯示在卡片上、檔案裡沒有電子郵件", realSnap.Plan == "pro" && !File.ReadAllText(ToolStatusLine.DataFile("agy")).Contains("someone@"));
                    var pro = snap.Meters.First(m => m.Key == "gemini-pro");
                    t.Check("過了重置時間：當作重置了", pro.Used == 0 && pro.WasReset);
                    p.Dispose();
                }
                finally { ToolStatusLine.HomeOverride = null; ToolStatusLine.DirOverride = null; }
            });

            t.Run("ToolStatusLineSettings", () =>
            {
                if (File.Exists(AppPaths.SettingsFile)) File.Delete(AppPaths.SettingsFile);
                var s = AppSettings.Load();
                t.Check("預設：沒有接上任何工具的狀態列", s.ToolStatusLines.Count == 0);
                s.ToolStatusLines["agy"] = new ToolBridge { On = true, Chain = "{\"command\":\"x\"}" };
                s.Save();
                var r = AppSettings.Load();
                t.Check("讀回：agy 已接上、原本的狀態列記著", r.ToolStatusLines.ContainsKey("agy") && r.ToolStatusLines["agy"].On && r.ToolStatusLines["agy"].Chain == "{\"command\":\"x\"}");
                File.Delete(AppPaths.SettingsFile);
            });
        }
    }
}
