using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;

namespace SentriPet
{
    /// <summary>What the settings page needs from the app (the controller, or a stand-in for --snapshot).</summary>
    interface ISettingsHost
    {
        AppSettings Settings { get; }
        UsageService Service { get; }
        List<ProviderView> Views { get; }
        /// <summary>The pace and the report of past weekly/monthly windows (#15, #16).</summary>
        UsageHistory History { get; }
        void ApplyWidgetSettings();
        void ChangeTheme(string id);
        void ChangeLanguage(string code);
        void RefreshViews();
        /// <summary>The usage report window (#18).</summary>
        void OpenReportWindow();
        /// <summary>usage.json and the local web page (#22): apply the switches.</summary>
        void ApplyExportSettings();
        /// <summary>The local web page's address while it runs, null otherwise.</summary>
        string UsageServerUrl { get; }
        /// <summary>Growing pets (#23): experience, level, achievements (null while starting).</summary>
        Progress Progress { get; }
        void ApplyGrowth();
        /// <summary>The user's themes (#24): open their folder (with the example the first time), read them again.</summary>
        void OpenThemesFolder();
        void ReloadThemes();
        /// <summary>The state editor (#34): pick a picture per state of a custom theme by dragging.</summary>
        void OpenStateEditor();
        /// <summary>New versions (#39): look now.</summary>
        void CheckForUpdates();
        /// <summary>Other accounts (#26): add one (null, or why not), remove one, its name or colour changed, its status line.</summary>
        string AddAccount(string kind, string folder);
        void RemoveAccount(Account a);
        void AccountChanged();
        string SetAccountStatusLine(Account a, bool on);
        /// <summary>Another tool's status line (#42): on or off; null, or what went wrong.</summary>
        string SetToolStatusLine(CatalogEntry e, bool on);
        /// <summary>Phone sync (3.0, #48): the pairing and the LAN server (null in the snapshots), apply the switches, unpair every phone.</summary>
        PhoneSync Phone { get; }
        void ApplyPhoneSettings();
        void RenewPhonePairing();
        List<string> PhoneAddresses(DateTime now);
        /// <summary>The relay "away from home" uses (#51): the user's own or SentriPet's; empty while there is none.</summary>
        string PhoneRelayUrl { get; }
    }

    /// <summary>
    /// The settings page (Avalonia port of the WPF SettingsWindow): themes with live previews, look, AI services,
    /// reminders, general. Changes apply at once and are saved shortly after.
    /// </summary>
    class SettingsWindow : Window
    {
        static readonly Color Bg = Palette.Hex("#14161C");
        static readonly Color PanelBg = Palette.Hex("#1B1E26");
        static readonly Color LineC = Palette.Hex("#2A2E39");
        static readonly Color TextC = Palette.Hex("#E8EAF0");
        static readonly Color SubC = Palette.Hex("#8F98A8");
        static readonly Color Accent = Palette.Hex("#7C9CFF");

        readonly ISettingsHost ctl;
        readonly WrapPanel gallery = new WrapPanel();
        readonly Dictionary<string, Button> cards = new Dictionary<string, Button>();
        readonly Dictionary<string, Border> previews = new Dictionary<string, Border>();
        readonly StackPanel providerList = new StackPanel();
        readonly StackPanel otherList = new StackPanel();
        readonly DispatcherTimer refresh, saveTimer;
        ToggleSwitch randomToggle;
        string providerSig;
        ScrollViewer scroller;
        Control reportAnchor;

        AppSettings S { get { return ctl.Settings; } }

        /// <summary>The page content (the snapshot renders it without a window).</summary>
        public Control Page { get; private set; }

        public SettingsWindow(ISettingsHost ctl)
        {
            this.ctl = ctl;
            Title = AppInfo.Name + " · " + L.T("設定");
            Width = 700;
            Height = 780;
            MinWidth = 560;
            MinHeight = 480;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            Background = G.B(Bg);
            Foreground = G.B(TextC);
            FontFamily = G.Ui;
            FontSize = 13;
            try { Icon = new WindowIcon(Avalonia.Platform.AssetLoader.Open(new Uri("avares://SentriPet/Assets/app.ico"))); } catch { }

            var root = new StackPanel { Margin = new Thickness(28, 20, 28, 30), Background = G.B(Bg) };
            BuildHeader(root);
            BuildThemes(root);
            BuildLook(root);
            BuildProviders(root);
            BuildResetCredits(root);
            BuildAlerts(root);
            BuildReport(root);
            BuildGrowth(root);
            BuildPhone(root);
            BuildExport(root);
            BuildGeneral(root);
            Page = root;
            Content = scroller = new ScrollViewer { Content = root, HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled };

            saveTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(600) };
            saveTimer.Tick += (s, e) => { saveTimer.Stop(); S.Save(); };
            refresh = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
            refresh.Tick += (s, e) => { RefreshProviders(); ShowLinesStatus(); };
            refresh.Start();
            Closed += (s, e) => { refresh.Stop(); HideQr(); if (saveTimer.IsEnabled) { saveTimer.Stop(); S.Save(); } };
            Opened += (s, e) => Dispatcher.UIThread.Post(RenderPreviews, DispatcherPriority.Background);
        }

        /// <summary>Scrolls to the quota-use report (the widget's menu opens it there).</summary>
        public void ShowReport()
        {
            Dispatcher.UIThread.Post(() =>
            {
                var p = reportAnchor != null && Page != null ? reportAnchor.TranslatePoint(new Point(0, 0), Page) : null;
                if (p.HasValue) scroller.Offset = new Vector(0, Math.Max(0, p.Value.Y - 12));
            }, DispatcherPriority.Background);
        }

        void SaveSoon()
        {
            saveTimer.Stop();
            saveTimer.Start();
        }

        // ------------------------------------------------------------------ layout helpers

        static TextBlock Txt(string s, double size, Color c, FontWeight w)
        {
            return new TextBlock { Text = s, FontSize = size, Foreground = G.B(c), FontWeight = w, TextWrapping = TextWrapping.Wrap };
        }

        StackPanel Section(StackPanel root, string title, string subtitle)
        {
            var head = Txt(title, 17, TextC, FontWeight.Bold);
            head.Margin = new Thickness(2, 26, 0, 4);
            root.Children.Add(head);
            if (subtitle != null)
            {
                var st = Txt(subtitle, 12, SubC, FontWeight.Normal);
                st.Margin = new Thickness(2, 0, 0, 10);
                root.Children.Add(st);
            }
            var body = new StackPanel();
            root.Children.Add(new Border
            {
                Background = G.B(PanelBg),
                BorderBrush = G.B(LineC),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(14),
                Padding = new Thickness(18, 6, 18, 6),
                Child = body,
            });
            return body;
        }

        void Row(StackPanel body, string label, string hint, Control control)
        {
            if (body.Children.Count > 0) body.Children.Add(new Border { Height = 1, Background = G.B(LineC) });
            var g = new Grid { Margin = new Thickness(0, 11, 0, 11) };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var left = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 16, 0) };
            left.Children.Add(Txt(label, 13.5, TextC, FontWeight.SemiBold));
            if (hint != null)
            {
                var h = Txt(hint, 11.5, SubC, FontWeight.Normal);
                h.Margin = new Thickness(0, 2, 0, 0);
                left.Children.Add(h);
            }
            g.Children.Add(left);
            if (control != null)
            {
                control.VerticalAlignment = VerticalAlignment.Center;
                Grid.SetColumn(control, 1);
                g.Children.Add(control);
            }
            body.Children.Add(g);
        }

        static ToggleSwitch Toggle(bool value, Action<bool> set)
        {
            var t = new ToggleSwitch { IsChecked = value, OnContent = "", OffContent = "", MinWidth = 0 };
            t.IsCheckedChanged += (s, e) => set(t.IsChecked == true);
            return t;
        }

        static Control SliderBox(double min, double max, double value, double step, Func<double, string> fmt, Action<double> set)
        {
            var sp = new StackPanel { Orientation = Orientation.Horizontal };
            var sl = new Slider { Minimum = min, Maximum = max, Value = value, Width = 190, TickFrequency = step, IsSnapToTickEnabled = true, VerticalAlignment = VerticalAlignment.Center };
            var lbl = new TextBlock { Text = fmt(value), Width = 92, TextAlignment = TextAlignment.Right, Foreground = G.B(SubC), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 0, 0) };
            sl.ValueChanged += (s, e) => { lbl.Text = fmt(e.NewValue); set(e.NewValue); };
            sp.Children.Add(sl);
            sp.Children.Add(lbl);
            return sp;
        }

        static Button Btn(string text, Action click)
        {
            var b = new Button { Content = text, Margin = new Thickness(0, 0, 8, 8), CornerRadius = new CornerRadius(9), Padding = new Thickness(14, 7) };
            b.Click += (s, e) =>
            {
                try { click(); }
                catch (Exception ex) { Log.Error("button " + text, ex); }
            };
            return b;
        }

        // ------------------------------------------------------------------ sections

        void BuildHeader(StackPanel root)
        {
            var t = new StackPanel();
            t.Children.Add(Txt(AppInfo.Name, 22, TextC, FontWeight.Bold));
            t.Children.Add(Txt("v" + AppInfo.Version + " · " + L.F("目前顯示 {0} 個 AI · 拖曳桌寵可移到任何一個螢幕", ctl.Views.Count), 12, SubC, FontWeight.Normal));
            root.Children.Add(t);
        }

        void BuildThemes(StackPanel root)
        {
            var body = Section(root, L.T("造型"), L.T("依照今天的心情挑一個吧，在桌寵上按右鍵也能隨時換"));
            gallery.Margin = new Thickness(-6, 10, -6, 8);
            foreach (var t in ThemeCatalog.Choices)
            {
                var info = t;
                var preview = new Border
                {
                    Height = 118,
                    CornerRadius = new CornerRadius(10),
                    Background = G.Lg(Palette.Hex("#3A6073"), Palette.Hex("#6D4C7D"), 35),
                    Padding = new Thickness(6),
                    ClipToBounds = true,
                    Child = new TextBlock { Text = L.T("繪製預覽中…"), Foreground = G.B(Colors.White, 0.6), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, FontSize = 11 },
                };
                previews[info.Id] = preview;
                var sp = new StackPanel();
                sp.Children.Add(preview);
                var name = Txt(info.Name, 13.5, TextC, FontWeight.Bold);
                name.Margin = new Thickness(2, 8, 0, 0);
                sp.Children.Add(name);
                var mood = Txt(info.Mood + " · " + info.Blurb, 11, SubC, FontWeight.Normal);
                mood.Margin = new Thickness(2, 2, 0, 2);
                sp.Children.Add(mood);
                var btn = new Button
                {
                    Content = sp,
                    Width = 190,
                    Margin = new Thickness(6),
                    Padding = new Thickness(8),
                    CornerRadius = new CornerRadius(12),
                    Background = G.B(Palette.Hex("#20242E")),
                    BorderThickness = new Thickness(2),
                    HorizontalContentAlignment = HorizontalAlignment.Stretch,
                };
                btn.Click += (s, e) => { ctl.ChangeTheme(info.Id); OnThemeChanged(); };
                cards[info.Id] = btn;
                gallery.Children.Add(btn);
            }
            body.Children.Add(gallery);
            randomToggle = Toggle(S.DailyRandomTheme, v =>
            {
                S.DailyRandomTheme = v;
                S.RandomThemeDate = null;
                SaveSoon();
            });
            Row(body, L.T("每天隨機換一個造型"), L.T("每天第一次見面時自動換成別的造型，給自己一點驚喜"), randomToggle);
            // the user's own themes (#24)
            var themeButtons = new StackPanel { Orientation = Orientation.Horizontal };
            themeButtons.Children.Add(Btn(L.T("打開造型資料夾"), ctl.OpenThemesFolder));
            themeButtons.Children.Add(Btn(L.T("重新載入"), ctl.ReloadThemes));
            themeButtons.Children.Add(Btn(L.T("編輯狀態圖片"), ctl.OpenStateEditor));
            themeButtons.Children.Add(Btn(L.T("說明"), () => Integration.OpenPath(Docs("custom-themes"))));
            Row(body, L.T("自訂造型"), L.T("在設定資料夾的 themes 裡放圖片和 theme.json 就能做自己的造型；第一次打開會附一個範例"), themeButtons);
            var problems = new List<string>();
            foreach (var spec in ThemeCatalog.CustomSpecs)
            {
                if (!spec.Usable) problems.Add(L.F("「{0}」不能用：{1}", spec.Name, spec.Problems.Count > 0 ? spec.Problems[spec.Problems.Count - 1] : "?"));
                foreach (var p in (spec.Usable ? spec.Problems : spec.Problems.Take(spec.Problems.Count - 1)).Take(4)) problems.Add(L.F("「{0}」：{1}", spec.Name, p));
            }
            if (problems.Count > 0)
            {
                var list = Txt(L.Finish(string.Join("\n", problems.Take(8).Select(x => "⚠ " + x))), 11.5, Palette.Hex("#FCA5A5"), FontWeight.Normal);
                list.Margin = new Thickness(0, -4, 0, 10);
                body.Children.Add(list);
            }
            OnThemeChanged();
        }

        public void OnThemeChanged()
        {
            foreach (var kv in cards) kv.Value.BorderBrush = G.B(kv.Key == S.Theme ? Accent : Colors.Transparent);
            if (randomToggle != null && randomToggle.IsChecked != S.DailyRandomTheme) randomToggle.IsChecked = S.DailyRandomTheme;
        }

        /// <summary>Draws each theme with the current (or sample) data into its card.</summary>
        public void RenderPreviews()
        {
            var data = ctl.Views.Count > 0 ? ctl.Views : MockData.A();
            foreach (var info in ThemeCatalog.Choices)
            {
                try
                {
                    var t = info.Create();
                    t.Attach(new Snapshots.PreviewHost());
                    t.Update(data);
                    for (int i = 0; i < 40; i++) t.Tick(1 / 30.0);
                    var bmp = Snapshots.RenderToBitmap(t.Root, 1.0);
                    previews[info.Id].Child = new Image { Source = bmp, Stretch = Stretch.Uniform, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
                }
                catch (Exception ex) { Log.Error("preview " + info.Id, ex); }
            }
        }

        void BuildLook(StackPanel root)
        {
            var body = Section(root, L.T("外觀"), null);
            Row(body, L.T("大小"), null, SliderBox(50, 200, Math.Round(S.Scale * 100), 5, v => Math.Round(v) + "%", v => { S.Scale = v / 100; ctl.ApplyWidgetSettings(); SaveSoon(); }));
            Row(body, L.T("不透明度"), L.T("調低一點可以若隱若現"), SliderBox(30, 100, Math.Round(S.Opacity * 100), 5, v => Math.Round(v) + "%", v => { S.Opacity = v / 100; ctl.ApplyWidgetSettings(); SaveSoon(); }));
            Row(body, L.T("永遠在最上層"), L.T("不會被其他視窗蓋住"), Toggle(S.AlwaysOnTop, v => { S.AlwaysOnTop = v; ctl.ApplyWidgetSettings(); SaveSoon(); }));
            if (Integration.CanDetectFullscreen)
                Row(body, L.T("全螢幕時自動躲起來"), L.T("看影片、玩遊戲、簡報時不會擋畫面"), Toggle(S.HideOnFullscreen, v => { S.HideOnFullscreen = v; SaveSoon(); }));
            if (Integration.CanClickThrough)
                Row(body, L.T("滑鼠穿透"), L.T("桌寵不會擋住點擊（要關閉請從系統匣圖示按右鍵）"), Toggle(S.ClickThrough, v => { S.ClickThrough = v; ctl.ApplyWidgetSettings(); SaveSoon(); }));
            Row(body, L.T("會說話"), L.T("偶爾冒出一句話、點牠會回應"), Toggle(S.Chatty, v => { S.Chatty = v; SaveSoon(); }));
            // your own lines (#25)
            var linesButtons = new StackPanel { Orientation = Orientation.Horizontal };
            linesButtons.Children.Add(Btn(L.T("開啟台詞檔"), () => { Integration.OpenPath(CustomLines.EnsureFile()); ShowLinesStatus(); }));
            linesButtons.Children.Add(Btn(L.T("說明"), () => Integration.OpenPath(Docs("custom-lines"))));
            Row(body, L.T("自訂台詞"), L.T("在設定資料夾的 lines.json 寫桌寵要說的話，依語言和事件分組；沒寫到的沿用內建台詞"), linesButtons);
            linesStatus = Txt("", 11.5, SubC, FontWeight.Normal);
            linesStatus.Margin = new Thickness(0, -4, 0, 8);
            body.Children.Add(linesStatus);
            ShowLinesStatus();
            Row(body, L.T("省電模式"), L.T("降低動畫幀率，筆電用電池時可以開"), Toggle(S.LowPower, v => { S.LowPower = v; ctl.ApplyWidgetSettings(); SaveSoon(); }));
            // (#21)
            Row(body, L.T("系統匣／選單列圖示顯示剩餘 %"), L.T("圖示直接畫出最低的剩餘額度，顏色跟著變"),
                Toggle(S.TrayNumber, v => { S.TrayNumber = v; ctl.ApplyWidgetSettings(); SaveSoon(); }));
            Row(body, L.T("只顯示在系統匣／選單列"), L.T("桌面上不放桌寵，只留顯示剩餘 % 的圖示；點圖示可以叫出桌寵"),
                Toggle(S.TrayOnly, v => { S.TrayOnly = v; ctl.ApplyWidgetSettings(); SaveSoon(); }));
        }

        void BuildProviders(StackPanel root)
        {
            var body = Section(root, L.T("AI 服務"), L.T("自動偵測電腦上的 AI 工具。資料只在本機讀取，不會上傳到任何地方。"));
            body.Children.Add(providerList);
            body.Children.Add(otherList);
            var buttons = new WrapPanel { Margin = new Thickness(0, 12, 0, 4) };
            buttons.Children.Add(Btn(L.T("重新偵測"), () => { ctl.Service.Redetect(); ctl.Service.RefreshNow(null); providerSig = null; }));
            buttons.Children.Add(Btn(L.T("重新載入外掛"), () => { ctl.Service.ReloadProviders(); providerSig = null; }));
            buttons.Children.Add(Btn(L.T("開啟外掛資料夾"), OpenPluginFolder));
            body.Children.Add(new Border { Height = 1, Background = G.B(LineC) });
            body.Children.Add(buttons);

            Row(body, L.T("Codex 即時查詢"), L.T("透過官方 codex app-server 讀取最新用量；設 0 只讀本機對話紀錄"),
                SliderBox(0, 30, S.CodexLiveMinutes, 1, v => v < 1 ? L.T("關閉") : L.F("每 {0} 分鐘", Math.Round(v)), v => { S.CodexLiveMinutes = (int)Math.Round(v); SaveSoon(); }));

            var box = new TextBox { Width = 150, Text = S.ClaudeWeeklyReset ?? "" };
            var hint = Txt("", 11, SubC, FontWeight.Normal);
            Action check = () =>
            {
                DateTime? next;
                if (string.IsNullOrWhiteSpace(box.Text)) hint.Text = L.T("留空 = 自動推算");
                else if (ClaudeProvider.TryParseWeekly(box.Text, out next)) hint.Text = L.F("下次重置：{0}（{1}後）", Fmt.When(next), Fmt.Countdown(next));
                else hint.Text = L.T("看不懂這個時間，例如：週四 23:00");
            };
            box.TextChanged += (s, e) =>
            {
                check();
                DateTime? next;
                if (string.IsNullOrWhiteSpace(box.Text) || ClaudeProvider.TryParseWeekly(box.Text, out next))
                {
                    S.ClaudeWeeklyReset = (box.Text ?? "").Trim();
                    SaveSoon();
                    ctl.Service.RefreshNow("claude");
                }
            };
            check();
            var right = new StackPanel();
            right.Children.Add(box);
            hint.Margin = new Thickness(0, 4, 0, 0);
            hint.MaxWidth = 180;
            right.Children.Add(hint);
            Row(body, L.T("Claude 每週重置時間（選填）"), L.T("Claude 的快取沒有重置時間，預設用歷史紀錄推算。想要精準，照 Claude 設定 → 用量 頁面上寫的時間填一次，例如「週四 23:00」"), right);
            var bridgeError = Txt("", 11, Palette.Hex("#FCA5A5"), FontWeight.Normal);
            bridgeError.IsVisible = false;
            ToggleSwitch bridge = null;
            bridge = Toggle(S.ClaudeStatusBridge && ClaudeStatusLine.IsConnected(), v =>
            {
                if (v == (S.ClaudeStatusBridge && ClaudeStatusLine.IsConnected())) return;
                try
                {
                    if (v) ClaudeStatusLine.Connect(S, Environment.ProcessPath);
                    else ClaudeStatusLine.Disconnect(S);
                    bridgeError.IsVisible = false;
                    SaveSoon();
                    ctl.Service.RefreshNow("claude");
                }
                catch (Exception ex)
                {
                    Log.Error("status line bridge", ex);
                    bridgeError.Text = L.F("沒辦法修改 Claude 的設定：{0}", ex.Message);
                    bridgeError.IsVisible = true;
                    bridge.IsChecked = !v;
                }
            });
            var bridgeBox = new StackPanel();
            bridgeBox.Children.Add(bridge);
            bridgeBox.Children.Add(bridgeError);
            bridgeError.MaxWidth = 200;
            Row(body, L.T("連接 Claude Code 狀態列（官方用量）"),
                L.T("在 ~/.claude/settings.json 加上狀態列設定：Claude Code 每次回覆都會把官方的用量與重置時間交給 SentriPet。原本的狀態列照常顯示，關掉時會還原。Linux 沒有 Claude 桌面版，要開這個才讀得到 Claude 用量"),
                bridgeBox);
            // the terminal signed in to another account than the desktop app (#36)
            Row(body, L.T("終端機是另一個 Claude 帳號"),
                L.T("桌面版和終端機的 Claude Code 登入不同帳號時打開：分成「Claude」（桌面版）和「Claude CLI」（終端機，數字來自上面的狀態列）兩隻，各自計算"),
                Toggle(S.ClaudeCliSeparate, v => { if (v == S.ClaudeCliSeparate) return; S.ClaudeCliSeparate = v; ctl.AccountChanged(); }));
            // other tools whose quota comes through their status line (#42): those on this computer, or already connected
            foreach (var entry in Catalog.Entries.Where(c => c.StatusLine != null))
            {
                var e = entry;
                ToolBridge tb;
                bool on = S.ToolStatusLines.TryGetValue(e.Id, out tb) && tb.On;
                if (!on && !e.Detect().Installed) continue;
                var error = Txt("", 11, Palette.Hex("#FCA5A5"), FontWeight.Normal);
                error.IsVisible = false;
                error.MaxWidth = 200;
                ToggleSwitch sw = null;
                sw = Toggle(on, v =>
                {
                    ToolBridge cur;
                    if (v == (S.ToolStatusLines.TryGetValue(e.Id, out cur) && cur.On)) return;
                    string problem = ctl.SetToolStatusLine(e, v);
                    error.Text = problem == null ? "" : L.F("沒辦法修改 {0} 的設定：{1}", e.Name, problem);
                    error.IsVisible = problem != null;
                    if (problem != null) sw.IsChecked = !v;
                });
                var toolBox = new StackPanel();
                toolBox.Children.Add(sw);
                toolBox.Children.Add(error);
                Row(body, L.F("連接 {0} 狀態列（官方額度）", e.Name),
                    L.F("在 {0} 加上狀態列設定：{1} 每次更新狀態列時，都會把官方的剩餘額度與重置時間交給 SentriPet。原本的狀態列照常顯示，關掉時會還原", e.StatusLine.Settings, e.Name),
                    toolBox);
            }
            // "done / waiting for you" (#14)
            var hookError = Txt("", 11, Palette.Hex("#FCA5A5"), FontWeight.Normal);
            hookError.IsVisible = false;
            hookError.MaxWidth = 200;
            var hookNotify = Toggle(S.AgentHookNotify, v => { S.AgentHookNotify = v; SaveSoon(); });
            var hookNotifyRow = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 6, 0, 0), IsVisible = S.AgentHooks };
            hookNotifyRow.Children.Add(new TextBlock { Text = L.T("同時跳通知"), Foreground = G.B(SubC), FontSize = 11.5, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) });
            hookNotifyRow.Children.Add(hookNotify);
            ToggleSwitch hooks = null;
            hooks = Toggle(S.AgentHooks && (AgentHooks.IsClaudeConnected() || AgentHooks.IsCodexConnected()), v =>
            {
                if (v == (S.AgentHooks && (AgentHooks.IsClaudeConnected() || AgentHooks.IsCodexConnected()))) return;   // (put back after an error)
                try
                {
                    if (v)
                    {
                        if (!AgentHooks.HasClaude && !AgentHooks.HasCodex) throw new InvalidOperationException(L.T("這台電腦上沒有找到 Claude Code 或 Codex"));
                        AgentHooks.Connect(S, Environment.ProcessPath, AgentHooks.HasClaude, AgentHooks.HasCodex);
                    }
                    else AgentHooks.Disconnect(S);
                    hookError.IsVisible = false;
                    hookNotifyRow.IsVisible = v;
                    SaveSoon();
                }
                catch (Exception ex)
                {
                    Log.Error("agent hooks", ex);
                    hookError.Text = L.F("沒辦法修改設定：{0}", ex.Message);
                    hookError.IsVisible = true;
                    S.AgentHooks = !v;
                    hooks.IsChecked = !v;
                }
            });
            hooks.HorizontalAlignment = HorizontalAlignment.Right;
            var hookBox = new StackPanel();
            hookBox.Children.Add(hooks);
            hookBox.Children.Add(hookNotifyRow);
            hookBox.Children.Add(hookError);
            // the notify program Codex had is gone (a Codex update replaced its folder) and SentriPet cannot find it
            string missingChain = S.AgentHooks ? AgentHooks.MissingChain(S) : null;
            if (missingChain != null)
            {
                var note = Txt(L.F("Codex 原本的通知程式找不到了（可能是 Codex 更新過），先不執行：{0}", Path.GetFileName(missingChain.Replace('\\', '/'))), 11, Palette.Hex("#FCD34D"), FontWeight.Normal);
                note.MaxWidth = 200;
                note.Margin = new Thickness(0, 6, 0, 0);
                ToolTip.SetTip(note, missingChain);
                hookBox.Children.Add(note);
            }
            Row(body, L.T("AI 做完或在等你時提醒"),
                L.T("Claude Code 做完較長的任務（超過 30 秒）、要你確認或在等你回覆時，那隻桌寵會跳起來告訴你；Codex 做完也會。會在 ~/.claude/settings.json 加上 hooks、在 ~/.codex/config.toml 設定 notify（修改前先備份，原本的設定都保留，關掉時還原）"),
                hookBox);
            Row(body, L.T("Claude 即時推算"), L.T("Claude 桌面版只偶爾記錄用量（新版大多在啟動時）。開啟後會讀 Claude Code 本機對話紀錄裡的 token 數（不讀內容），推算之後的用量，數字前面會標「≈」"),
                Toggle(S.ClaudeEstimate, v => { S.ClaudeEstimate = v; SaveSoon(); ctl.Service.RefreshNow("claude"); }));
            BuildAccounts(body);
            RefreshProviders();
        }

        StackPanel accountList;
        TextBlock accountError;

        /// <summary>Other accounts (#26): a Claude Code or Codex settings folder per extra pet, with its name and colour.</summary>
        void BuildAccounts(StackPanel body)
        {
            var add = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right, MaxWidth = 270 };
            add.Children.Add(Btn(L.T("新增 Claude Code 帳號"), () => PickAccount("claude")));
            add.Children.Add(Btn(L.T("新增 Codex 帳號"), () => PickAccount("codex")));
            Row(body, L.T("其他帳號"),
                L.T("同時有公司和個人帳號時，選另一個 Claude Code 設定資料夾（CLAUDE_CONFIG_DIR）或 Codex 資料夾（CODEX_HOME），每個資料夾會是一隻獨立的桌寵。SentriPet 不讀任何登入資料"),
                add);
            accountError = Txt("", 11.5, Palette.Hex("#FCA5A5"), FontWeight.Normal);
            accountError.IsVisible = false;
            accountError.Margin = new Thickness(0, -4, 0, 8);
            body.Children.Add(accountError);
            accountList = new StackPanel();
            body.Children.Add(accountList);
            FillAccounts();
        }

        async void PickAccount(string kind)
        {
            try
            {
                var picked = await StorageProvider.OpenFolderPickerAsync(new Avalonia.Platform.Storage.FolderPickerOpenOptions
                {
                    Title = kind == "claude" ? L.T("選 Claude Code 的設定資料夾（CLAUDE_CONFIG_DIR）") : L.T("選 Codex 的資料夾（CODEX_HOME）"),
                    AllowMultiple = false,
                });
                var folder = picked.FirstOrDefault();
                if (folder == null) return;
                string path = Avalonia.Platform.Storage.StorageProviderExtensions.TryGetLocalPath(folder);
                ShowAccountProblem(path == null ? L.T("找不到這個資料夾") : ctl.AddAccount(kind, path));
                FillAccounts();
                providerSig = null;
            }
            catch (Exception ex) { Log.Error("add account", ex); ShowAccountProblem(ex.Message); }
        }

        void ShowAccountProblem(string problem)
        {
            accountError.Text = problem ?? "";
            accountError.IsVisible = problem != null;
        }

        void FillAccounts()
        {
            accountList.Children.Clear();
            foreach (var a in S.Accounts.ToList())
            {
                var acct = a;
                var box = new StackPanel();
                var top = new Grid();
                top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                top.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                Rgba color;
                if (a.Color == null || !Rgba.TryParse(a.Color, out color)) color = Rgba.Hex(a.Kind == "claude" ? "#D97757" : "#6C7BFF");
                var dot = new Avalonia.Controls.Shapes.Ellipse { Width = 12, Height = 12, Fill = G.B(color.ToColor()), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) };
                top.Children.Add(dot);
                var name = new TextBox { Text = a.Name, Width = 200, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center };
                Action commit = () =>
                {
                    string n = (name.Text ?? "").Trim();
                    if (n.Length == 0 || n == acct.Name) { name.Text = acct.Name; return; }
                    acct.Name = n;
                    ctl.AccountChanged();
                    providerSig = null;
                };
                name.LostFocus += (s, e) => commit();
                name.KeyDown += (s, e) => { if (e.Key == Avalonia.Input.Key.Enter) commit(); };
                Grid.SetColumn(name, 1);
                top.Children.Add(name);
                var remove = Btn(L.T("移除"), () => { ctl.RemoveAccount(acct); FillAccounts(); providerSig = null; });
                remove.Margin = new Thickness(8, 0, 0, 0);
                Grid.SetColumn(remove, 2);
                top.Children.Add(remove);
                box.Children.Add(top);

                var where = Txt(L.F("{0}：{1}", a.Kind == "claude" ? "Claude Code" : "Codex", AppPaths.ShortPath(a.Home)), 11.5, SubC, FontWeight.Normal);
                where.Margin = new Thickness(22, 4, 0, 4);
                box.Children.Add(where);

                var chips = new WrapPanel { Margin = new Thickness(22, 2, 0, 4) };
                foreach (var c in AccountSetup.Colors)
                {
                    string hex = c;
                    var chip = new Button
                    {
                        Width = 20, Height = 20, Padding = new Thickness(0), Margin = new Thickness(0, 0, 6, 0), CornerRadius = new CornerRadius(10),
                        Background = G.B(Palette.Hex(hex)),
                        BorderBrush = G.B(string.Equals(a.Color, hex, StringComparison.OrdinalIgnoreCase) ? Colors.White : Colors.Transparent),
                        BorderThickness = new Thickness(2),
                    };
                    chip.Click += (s, e) => { acct.Color = hex; ctl.AccountChanged(); FillAccounts(); providerSig = null; };
                    chips.Children.Add(chip);
                }
                box.Children.Add(chips);

                if (a.Kind == "claude")
                {
                    var err = Txt("", 11, Palette.Hex("#FCA5A5"), FontWeight.Normal);
                    err.IsVisible = false;
                    ToggleSwitch sl = null;
                    sl = Toggle(a.StatusLine && ClaudeStatusLine.IsConnected(a), v =>
                    {
                        if (v == (acct.StatusLine && ClaudeStatusLine.IsConnected(acct))) return;
                        string problem = ctl.SetAccountStatusLine(acct, v);
                        err.Text = problem == null ? "" : L.F("沒辦法修改 Claude 的設定：{0}", problem);
                        err.IsVisible = problem != null;
                        if (problem != null) sl.IsChecked = !v;
                    });
                    var line = new Grid { Margin = new Thickness(22, 4, 0, 0) };
                    line.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                    line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                    var lt = new StackPanel { Margin = new Thickness(0, 0, 14, 0) };
                    lt.Children.Add(Txt(L.T("連接這個帳號的 Claude Code 狀態列"), 12, TextC, FontWeight.SemiBold));
                    lt.Children.Add(Txt(L.T("Claude 桌面版只記錄登入的那個帳號，其他帳號的用量要靠它的狀態列（在這個資料夾的 settings.json 加上設定，原本的狀態列照常顯示，關掉時還原）"), 11, SubC, FontWeight.Normal));
                    lt.Children.Add(err);
                    line.Children.Add(lt);
                    Grid.SetColumn(sl, 1);
                    sl.VerticalAlignment = VerticalAlignment.Center;
                    line.Children.Add(sl);
                    box.Children.Add(line);
                }
                accountList.Children.Add(new Border
                {
                    Child = box,
                    Background = G.B(Palette.Hex("#20242E")),
                    CornerRadius = new CornerRadius(10),
                    Padding = new Thickness(12, 10, 12, 10),
                    Margin = new Thickness(0, 0, 0, 10),
                });
            }
        }

        void OpenPluginFolder()
        {
            AppPaths.EnsureProvidersDir();
            string src = Path.Combine(AppPaths.ExeDir, "examples", "providers");
            try
            {
                if (Directory.Exists(src))
                    foreach (var f in Directory.GetFiles(src))
                    {
                        string dest = Path.Combine(AppPaths.ProvidersDir, Path.GetFileName(f));
                        if (!File.Exists(dest)) File.Copy(f, dest);
                    }
            }
            catch (Exception ex) { Log.Error("copy examples", ex); }
            Integration.OpenPath(AppPaths.ProvidersDir);
        }

        void RefreshProviders()
        {
            var svc = ctl.Service;
            if (svc == null) return;
            var rows = new List<Tuple<Provider, Detection, Snapshot>>();
            foreach (var p in svc.Providers) rows.Add(Tuple.Create(p, svc.DetectionFor(p.Id), svc.SnapshotFor(p.Id)));
            var hits = svc.CatalogHits;
            var sig = new StringBuilder();
            foreach (var r in rows) sig.Append(r.Item1.Id).Append(StatusText(r.Item2, r.Item3)).Append(S.IsEnabled(r.Item1.Id)).Append('|');
            foreach (var h in hits) sig.Append(h.Key.Id).Append(',');
            if (sig.ToString() == providerSig) return;
            providerSig = sig.ToString();

            providerList.Children.Clear();
            foreach (var r in rows.OrderBy(x => x.Item2 != null && x.Item2.Installed ? 0 : 1))
            {
                var p = r.Item1;
                var d = r.Item2;
                bool installed = d != null && d.Installed;
                if (providerList.Children.Count > 0) providerList.Children.Add(new Border { Height = 1, Background = G.B(LineC) });
                var g = new Grid { Margin = new Thickness(0, 11, 0, 11), Opacity = installed ? 1 : 0.55 };
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                g.Children.Add(new Avalonia.Controls.Shapes.Ellipse { Width = 12, Height = 12, Fill = G.B(G.Vivid(p.Color)), Margin = new Thickness(0, 4, 12, 0), VerticalAlignment = VerticalAlignment.Top });
                var info = new StackPanel { Margin = new Thickness(0, 0, 12, 0) };
                Grid.SetColumn(info, 1);
                var nameRow = new StackPanel { Orientation = Orientation.Horizontal };
                nameRow.Children.Add(Txt(p.Name, 14, TextC, FontWeight.Bold));
                if (!p.BuiltIn)
                {
                    var pill = G.Pill(Txt(L.T("外掛"), 10, Accent, FontWeight.SemiBold), G.B(Accent, 0.15), 6, new Thickness(6, 0, 6, 1));
                    pill.Margin = new Thickness(8, 2, 0, 0);
                    nameRow.Children.Add(pill);
                }
                info.Children.Add(nameRow);
                info.Children.Add(Txt(installed ? L.F("偵測到：{0}", d.EvidenceText) : (d != null && d.Hint != null ? d.Hint : L.T("這台電腦上沒有偵測到")), 11.5, SubC, FontWeight.Normal));
                if (installed)
                {
                    var st = Txt(StatusText(d, r.Item3), 11.5, r.Item3 != null && r.Item3.Error != null && !r.Item3.Offline ? Palette.Hex("#FCA5A5") : Palette.Hex("#86EFAC"), FontWeight.Normal);
                    st.Margin = new Thickness(0, 2, 0, 0);
                    info.Children.Add(st);
                }
                g.Children.Add(info);
                var id = p.Id;
                Control right;
                if (installed) right = Toggle(S.IsEnabled(id), v => { S.Enabled[id] = v; SaveSoon(); providerSig = null; ctl.RefreshViews(); });
                else right = Txt(L.T("未安裝"), 12, SubC, FontWeight.Normal);
                right.VerticalAlignment = VerticalAlignment.Center;
                Grid.SetColumn(right, 2);
                g.Children.Add(right);
                providerList.Children.Add(g);
            }

            otherList.Children.Clear();
            if (hits.Count > 0)
            {
                otherList.Children.Add(new Border { Height = 1, Background = G.B(LineC) });
                var t = Txt(L.T("其他偵測到的 AI（還沒有用量來源，可以寫外掛接上）"), 12, SubC, FontWeight.SemiBold);
                t.Margin = new Thickness(0, 10, 0, 4);
                otherList.Children.Add(t);
                foreach (var h in hits)
                {
                    var line = Txt("•  " + h.Key.Name + " — " + h.Value.EvidenceText, 12, TextC, FontWeight.Normal);
                    line.Margin = new Thickness(6, 2, 0, 2);
                    otherList.Children.Add(line);
                }
                otherList.Children.Add(new Border { Height = 8 });
            }
        }

        static string StatusText(Detection d, Snapshot s)
        {
            if (d == null) return L.T("偵測中…");
            if (!d.Installed) return "";
            if (s == null) return L.T("讀取中…");
            if (s.Offline) return s.Error ?? L.T("離線");
            if (s.Error != null) return "✗ " + s.Error;
            var meters = string.Join(L.T("、"), s.Meters.Take(3).Select(m => L.F("{0} 剩 {1}", m.Label, m.Unlimited ? "∞" : Fmt.Pct(m.Remaining))));
            string when = s.ObservedAt.HasValue ? s.ObservedAt.Value.ToLocalTime().ToString("HH:mm") : "";
            return "✓ " + meters + " · " + (s.Source ?? "") + (when.Length > 0 ? " · " + when : "") + (s.Stale ? " · " + L.T("資料較舊") : "");
        }

        /// <summary>(#44) Reset credits: the ones the AIs tell (Codex), and the ones the user entered for the others.</summary>
        void BuildResetCredits(StackPanel root)
        {
            var body = Section(root, L.T("重置券"), L.T("Codex 會自己告訴 SentriPet 有幾張重置券；其他 AI 發給你重置券時，在這裡登記到期日。到期前會提醒你，額度提前重置時自動扣掉一張"));
            var list = new StackPanel();
            body.Children.Add(list);
            Func<string, string> nameOf = id => { var p = ctl.Service.Providers.FirstOrDefault(x => x.Id == id); return p != null ? p.Name : id; };
            Func<string, bool> official = id =>
            {
                var v = ctl.Views.FirstOrDefault(x => x.Id == id);
                return v != null && v.Snap != null && v.Snap.ResetCredits != null && !v.Snap.ResetCredits.Manual;
            };
            Action fill = null;
            fill = () =>
            {
                list.Children.Clear();
                var now = DateTime.UtcNow;
                foreach (var v in ctl.Views.Where(x => official(x.Id)))
                {
                    var rc = v.Snap.ResetCredits;
                    Row(list, v.Name, rc.Available > 0 ? rc.Describe() : L.T("目前沒有重置券"), Txt(L.T("官方資料"), 11.5, SubC, FontWeight.Normal));
                }
                foreach (var c in S.ManualResetCredits.Where(x => !x.ExpiresAt.HasValue || x.ExpiresAt.Value > now).OrderBy(x => x.ExpiresAt ?? DateTime.MaxValue).ToList())
                {
                    var credit = c;
                    var del = Btn(L.T("刪除"), () => { S.ManualResetCredits.Remove(credit); SaveSoon(); ctl.RefreshViews(); fill(); });
                    del.Margin = new Thickness(0);
                    Row(list, nameOf(c.Provider), c.ExpiresAt.HasValue ? L.F("手動登記，{0} 到期", Fmt.When(c.ExpiresAt)) : L.T("手動登記，沒有到期日"), del);
                }
                if (list.Children.Count == 0) Row(list, L.T("目前沒有重置券"), null, null);
            };
            fill();

            // a credit an AI gave out but doesn't show in its own data
            var ais = ctl.Views.Select(v => new KeyValuePair<string, string>(v.Id, v.Name))
                .Concat(ctl.Service.Providers.Where(p => { var d = ctl.Service.DetectionFor(p.Id); return d != null && d.Installed; }).Select(p => new KeyValuePair<string, string>(p.Id, p.Name)))
                .Where(x => !official(x.Key)).GroupBy(x => x.Key).Select(g => g.First()).ToList();
            var pick = new ComboBox { MinWidth = 130, ItemsSource = ais.Select(p => p.Value).ToList(), SelectedIndex = ais.Count > 0 ? 0 : -1, Margin = new Thickness(0, 0, 8, 8) };
            var date = new TextBox { Width = 130, Text = "", Margin = new Thickness(0, 0, 8, 8) };
            var msg = Txt(L.T("到期日例如 12/31 或 2026-12-31；留空 = 不會到期"), 11, SubC, FontWeight.Normal);
            msg.MaxWidth = 300;
            var add = Btn(L.T("登記"), () =>
            {
                if (pick.SelectedIndex < 0 || pick.SelectedIndex >= ais.Count) return;
                DateTime? exp;
                if (!ManualResetCredit.TryParseExpiry(date.Text, DateTime.Now, out exp)) { msg.Text = L.T("看不懂這個日期（或已經過了），例如 12/31 或 2026-12-31"); return; }
                S.ManualResetCredits.Add(new ManualResetCredit { Provider = ais[pick.SelectedIndex].Key, AddedAt = DateTime.UtcNow, ExpiresAt = exp });
                date.Text = "";
                msg.Text = L.F("已登記 {0} 的重置券", ais[pick.SelectedIndex].Value);
                SaveSoon();
                ctl.RefreshViews();
                fill();
            });
            var line = new WrapPanel();
            line.Children.Add(pick);
            line.Children.Add(date);
            line.Children.Add(add);
            var right = new StackPanel { MaxWidth = 330 };
            right.Children.Add(line);
            right.Children.Add(msg);
            if (ais.Count > 0)
                Row(body, L.T("登記一張重置券"), L.T("AI 發了重置券、它的資料裡卻看不到時（例如活動或補償），選 AI、填到期日"), right);
        }

        void BuildAlerts(StackPanel root)
        {
            var body = Section(root, L.T("提醒"), null);
            Row(body, L.T("額度提醒通知"), Integration.NotificationHint, Toggle(S.Notifications, v => { S.Notifications = v; SaveSoon(); }));
            Row(body, L.T("催我用完週額度"), L.T("每週／每月額度快重置、卻還剩不少時，桌寵會拿鬧鐘催你把它用掉：剩 2 天（還有 30% 以上）開始提醒，最後一天、最後 6 小時會越催越勤，並各跳一次通知"),
                Toggle(S.UseItReminder, v => { S.UseItReminder = v; SaveSoon(); ctl.RefreshViews(); }));
            Row(body, L.T("勿擾時段"), L.T("這段時間不跳通知、桌寵不主動說話（點牠還是會回應），數字照常顯示；右鍵選單也可以暫停提醒 1 小時"), QuietHoursBox());
            Row(body, L.T("提醒門檻"), L.T("用量超過這個比例時提醒一次"), SliderBox(50, 95, S.WarnAt, 5, v => L.F("用掉 {0}%", Math.Round(v)), v => { S.WarnAt = (int)Math.Round(v); SaveSoon(); }));
            Row(body, L.T("緊急門檻"), L.T("快用完時再提醒一次"), SliderBox(60, 100, S.CriticalAt, 1, v => L.F("用掉 {0}%", Math.Round(v)), v => { S.CriticalAt = (int)Math.Round(v); SaveSoon(); }));
        }

        /// <summary>How much of each weekly/monthly window was used (#16): the last 8 windows as bars, and the average.</summary>
        void BuildReport(StackPanel root)
        {
            int at = root.Children.Count;
            var body = Section(root, L.T("額度利用率"), L.T("每週／每月額度重置時，記下那一期用掉多少，看看有沒有浪費"));
            reportAnchor = root.Children[at];
            var results = ctl.History != null ? ctl.History.Results : new List<WindowResult>();
            if (results.Count == 0)
                Row(body, L.T("還沒有紀錄"), L.T("每週額度重置一次之後，這裡就會出現那一週用掉多少"), null);
            foreach (var g in results.GroupBy(r => r.Key))
            {
                var last = g.OrderBy(r => r.EndedAt).ToList();
                if (last.Count > 8) last = last.GetRange(last.Count - 8, 8);
                var newest = last[last.Count - 1];
                // (the window in progress, when this quota is shown right now)
                var view = ctl.Views.FirstOrDefault(v => v.Id == newest.Provider);
                var current = view != null ? view.Meters.FirstOrDefault(m => m.Key == newest.Meter && !m.Unlimited) : null;
                var bars = ReportChart.Bars(last, current, 40, 26, true);
                bars.HorizontalAlignment = HorizontalAlignment.Right;
                Row(body, newest.Name + " · " + newest.Label,
                    L.F("最近 {0} 期平均用掉 {1}，最近一期 {2}", last.Count, Fmt.Pct(last.Average(r => r.Used)), Fmt.Pct(newest.Used)),
                    bars);
            }
            Row(body, L.T("重置時跳通知總結"), L.T("週額度重置時桌寵會說那一期用掉多少；開啟後也會跳一則通知"),
                Toggle(S.WeeklyReport, v => { S.WeeklyReport = v; SaveSoon(); }));
            Row(body, L.T("用量報告"), L.T("每天用了多少 token、專案排行、模型，最近 7 或 30 天（右鍵選單 → 額度利用率 → 查看完整報告 也能打開）"),
                Btn(L.T("打開用量報告"), ctl.OpenReportWindow));
        }

        StackPanel growthBody;

        /// <summary>The level changed or growing pets were turned on or off: show it again.</summary>
        public void OnGrowthChanged()
        {
            if (growthBody != null) FillGrowth();
        }

        /// <summary>Growing pets (#23): on/off, the level with its experience bar, and the achievements.</summary>
        void BuildGrowth(StackPanel root)
        {
            var body = Section(root, L.T("成長與成就"), L.T("把額度用好、每天打開，桌寵就會升級；重點是有計畫地用完，不是用越多越好"));
            Row(body, L.T("養成與成就"), L.T("顯示等級、升級時換上新配件（果凍桌寵）、解鎖成就時說一聲"),
                Toggle(S.Growth, v => { S.Growth = v; SaveSoon(); ctl.ApplyGrowth(); }));
            growthBody = new StackPanel();
            body.Children.Add(growthBody);
            FillGrowth();
        }

        void FillGrowth()
        {
            growthBody.Children.Clear();
            var p = ctl.Progress;
            growthBody.IsVisible = S.Growth && p != null;
            if (!growthBody.IsVisible) return;
            growthBody.Children.Add(new Border { Height = 1, Background = G.B(LineC) });

            // the level and its experience bar
            int lv = p.Level, from = Progress.XpFor(lv), to = Progress.XpFor(lv + 1);
            var head = new Grid { Margin = new Thickness(0, 12, 0, 0) };
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var big = Txt("Lv " + lv, 26, Palette.Hex("#FCD34D"), FontWeight.Black);
            big.FontFamily = G.Num;
            big.Margin = new Thickness(0, 0, 16, 0);
            big.VerticalAlignment = VerticalAlignment.Center;
            head.Children.Add(big);
            var bars = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            Border fill;
            var bar = G.Bar(360, 8, G.B(Colors.White, 0.1), out fill);
            fill.Background = G.Lg(Palette.Hex("#FDE68A"), Palette.Hex("#F59E0B"), 0);
            fill.Width = Math.Max(4, 360.0 * (p.Xp - from) / Math.Max(1, to - from));
            bar.HorizontalAlignment = HorizontalAlignment.Left;
            bars.Children.Add(bar);
            var next = p.NextAccessory;
            string line = L.F("{0} XP · 再 {1} XP 升到 Lv {2}", p.Xp, to - p.Xp, lv + 1);
            if (next.HasValue) line = L.Finish(line + " · " + L.F("Lv {0} 解鎖「{1}」", next.Value.Key, L.T(next.Value.Value)));
            var info = Txt(line, 11.5, SubC, FontWeight.Normal);
            info.Margin = new Thickness(0, 5, 0, 0);
            bars.Children.Add(info);
            Grid.SetColumn(bars, 1);
            head.Children.Add(bars);
            growthBody.Children.Add(head);
            var how = Txt(L.F("連續 {0} 天（最長 {1} 天）。經驗值：每期週／月額度結束時，用到 90% 以上而且沒有太早用完 +30、70% 以上 +20、40% 以上 +10；每天打開 +{2}；解鎖成就另外加分",
                              p.Streak, p.BestStreak, Progress.DailyXp), 11.5, SubC, FontWeight.Normal);
            how.Margin = new Thickness(0, 8, 0, 10);
            growthBody.Children.Add(how);

            // the achievements, two to a row
            var grid = new Grid { Margin = new Thickness(0, 0, 0, 10) };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var history = ctl.History != null ? ctl.History.Results : new List<WindowResult>();
            for (int i = 0; i < Progress.All.Count; i++)
            {
                if (i % 2 == 0) grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                var tile = AchievementTile(Progress.All[i], p, history);
                Grid.SetRow(tile, i / 2);
                Grid.SetColumn(tile, i % 2);
                grid.Children.Add(tile);
            }
            growthBody.Children.Add(grid);
        }

        Control AchievementTile(Achievement a, Progress p, List<WindowResult> history)
        {
            DateTime when;
            bool got = p.Unlocked.TryGetValue(a.Id, out when);
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var star = Txt(got ? "★" : "☆", 20, got ? Palette.Hex("#FCD34D") : Palette.Hex("#4B5263"), FontWeight.Bold);   // i18n-ignore
            star.Margin = new Thickness(0, 0, 9, 0);
            star.VerticalAlignment = VerticalAlignment.Top;
            g.Children.Add(star);
            var text = new StackPanel();
            text.Children.Add(Txt(L.Finish(L.T(a.Name) + "  +" + a.Xp + " XP"), 12.5, got ? TextC : SubC, FontWeight.SemiBold));
            text.Children.Add(Txt(L.T(a.Description), 11, SubC, FontWeight.Normal));
            string state = got ? L.F("{0} 解鎖", when.ToLocalTime().ToString("yyyy-MM-dd")) : p.ProgressOf(a, history);
            if (state != null)
            {
                var st = Txt(state, 11, got ? Palette.Hex("#86EFAC") : Palette.Hex("#93C5FD"), FontWeight.SemiBold);
                st.Margin = new Thickness(0, 2, 0, 0);
                text.Children.Add(st);
            }
            Grid.SetColumn(text, 1);
            g.Children.Add(text);
            return new Border
            {
                Child = g,
                Margin = new Thickness(0, 0, 8, 8),
                Padding = new Thickness(10, 8, 10, 9),
                CornerRadius = new CornerRadius(10),
                Background = G.B(got ? Palette.Hex("#2A2616") : Palette.Hex("#20232C")),
                BorderBrush = G.B(got ? Palette.Hex("#5C4A1A") : LineC),
                BorderThickness = new Thickness(1),
                Opacity = got ? 1 : 0.85,
            };
        }

        /// <summary>A page in docs/ on GitHub, the Chinese one for Chinese.</summary>
        public static string Docs(string name)
        {
            return "https://github.com/daven55663/SentriPet-AI/blob/main/docs/" + name + (L.Current.StartsWith("zh") ? ".zh-TW" : "") + ".md";
        }

        /// <summary>The format of usage.json and the OBS page's options (docs/usage-json.md).</summary>
        public static string UsageJsonDocs { get { return Docs("usage-json"); } }

        TextBlock linesStatus;
        string linesShown;

        /// <summary>How many of the user's lines are in use, and what is wrong with lines.json (#25). Called again while the page is open.</summary>
        void ShowLinesStatus()
        {
            if (linesStatus == null) return;
            string text = "";
            if (CustomLines.Exists)
            {
                text = L.F("目前的語言有 {0} 句自訂台詞", CustomLines.Count) + (CustomLines.Mix ? L.T("（和內建的台詞混著說）") : "");
                foreach (var p in CustomLines.Problems.Take(5)) text += "\n⚠ " + p;
                if (CustomLines.Problems.Count > 5) text += "\n" + L.F("……還有 {0} 個問題", CustomLines.Problems.Count - 5);
            }
            var theme = CustomLines.Theme;   // (#28)
            if (theme != null && theme.Count > 0)
                text += (text.Length > 0 ? "\n" : "") + L.F("目前的造型附帶 {0} 句台詞", theme.Count) + (theme.Mix ? L.T("（和內建的台詞混著說）") : "");
            text = L.Finish(text);
            if (text == linesShown) return;
            linesShown = text;
            linesStatus.Text = text;
            linesStatus.IsVisible = text.Length > 0;
            linesStatus.Foreground = G.B(CustomLines.Problems.Count > 0 ? Palette.Hex("#FCA5A5") : SubC);
        }
        StackPanel serverInfo;
        StackPanel phoneInfo, qrHost;
        Button qrButton;
        DispatcherTimer qrTimer;

        /// <summary>Phone sync (3.0, #48): on/off, directly on the same Wi-Fi, the pairing QR code, unpairing every phone.</summary>
        void BuildPhone(StackPanel root)
        {
            var body = Section(root, L.T("手機"), L.T("在 iPhone 與 Android 的主畫面、鎖定畫面小工具看用量。手機 App 正在開發中（3.0）。"));
            PhoneSection = body.Parent as Control;
            Row(body, L.T("手機同步"), L.T("把用量加密後交給配對的手機：各 AI 的名稱、方案、剩餘 %、重置時間，以及做完或等你回覆的時間；不含電子郵件、資料夾路徑與對話內容。只有掃過這台電腦 QR code 的手機解得開。"),
                Toggle(S.PhoneSync, v => { S.PhoneSync = v; ctl.ApplyPhoneSettings(); SaveSoon(); ShowPhone(); }));
            phoneInfo = new StackPanel();
            body.Children.Add(phoneInfo);
            ShowPhone();
            body.Children.Add(new Border { Height = 1, Background = G.B(LineC) });
            var buttons = new WrapPanel { Margin = new Thickness(0, 12, 0, 4) };
            buttons.Children.Add(Btn(L.T("運作方式與隱私"), () => Integration.OpenPath(Docs("phone-sync"))));
            buttons.Children.Add(Btn(L.T("手機 App 開發進度"), () => Integration.OpenPath(AppInfo.Repository + "/issues/47")));
            body.Children.Add(buttons);
        }

        /// <summary>The phone section's panel (the snapshot renders it with the QR code shown).</summary>
        internal Control PhoneSection { get; private set; }

        /// <summary>Shows the pairing QR code as the button would (the snapshot and the self-test).</summary>
        internal void ShowPhoneQr() { if (qrHost != null && !qrHost.IsVisible) ToggleQr(); }

        /// <summary>The rows under the switch while phone sync is on.</summary>
        void ShowPhone()
        {
            HideQr();
            phoneInfo.Children.Clear();
            phoneInfo.IsVisible = S.PhoneSync;
            if (!S.PhoneSync) return;
            var phone = ctl.Phone;
            var rows = new StackPanel();
            phoneInfo.Children.Add(new Border { Height = 1, Background = G.B(LineC) });
            phoneInfo.Children.Add(rows);
            Row(rows, L.T("同一個 Wi-Fi 時直接傳"),
                Os.Windows ? L.T("手機和這台電腦在同一個網路時，直接向電腦拿資料，不經過任何伺服器。第一次開啟時 Windows 會詢問是否允許 SentriPet 使用網路，請允許「私人網路」。")
                           : L.T("手機和這台電腦在同一個網路時，直接向電腦拿資料，不經過任何伺服器。"),
                Toggle(S.PhoneLan, v => { S.PhoneLan = v; ctl.ApplyPhoneSettings(); SaveSoon(); ShowPhone(); }));
            if (S.PhoneLan && phone != null && !phone.ServerRunning)
            {
                var busy = Txt(L.F("連接埠 {0} 被別的程式用了：請把設定資料夾裡 settings.json 的 phonePort 改成別的數字，再重新打開這個開關", S.PhonePort), 12, Palette.Hex("#FCA5A5"), FontWeight.Normal);
                busy.Margin = new Thickness(0, -4, 0, 10);
                rows.Children.Add(busy);
            }
            Row(rows, L.T("在外面也能看"), L.T("手機不在同一個 Wi-Fi 時，經由加密中繼取得用量，Claude Code 或 Codex 做完、等你回覆時也會收到通知；中繼只拿得到密文。手機每 14 天要連上這台電腦的 Wi-Fi 一次，才能繼續在外面查看。"),
                Toggle(S.PhoneRemote, v => { S.PhoneRemote = v; ctl.ApplyPhoneSettings(); SaveSoon(); ShowPhone(); }));
            if (S.PhoneRemote) rows.Children.Add(RemoteStatus(phone));
            qrButton = Btn(L.T("顯示 QR code"), ToggleQr);
            Row(rows, L.T("配對手機"), L.T("用 SentriPet 手機 App 掃描 QR code。QR code 裡有解開資料的金鑰，不要讓別人拍到，直播或分享螢幕時也別打開。"), qrButton);
            qrHost = new StackPanel { IsVisible = false, Margin = new Thickness(0, 0, 0, 12) };
            rows.Children.Add(qrHost);
            Row(rows, L.T("解除所有手機的配對"), L.T("換一把新的金鑰，之前配對的手機就收不到資料，要重新掃描"),
                Btn(L.T("換新金鑰"), () => { ctl.RenewPhonePairing(); ShowPhone(); }));
        }

        /// <summary>Where "away from home" stands: no relay yet, waiting for the phone on the same Wi-Fi, valid until when, expired.</summary>
        Control RemoteStatus(PhoneSync phone)
        {
            var now = DateTime.UtcNow;
            var state = phone != null ? phone.Remote(now) : PhoneSync.RemoteState.NoRelay;
            string text;
            bool warn = false;
            switch (state)
            {
                case PhoneSync.RemoteState.NoRelay:
                    text = L.T("SentriPet 的中繼還沒開放。自行架設的中繼，可以把位址填在設定資料夾裡 settings.json 的 phoneRelay。");
                    warn = true;
                    break;
                case PhoneSync.RemoteState.WaitingForPhone:
                    text = S.PhoneLan ? L.T("等手機在同一個 Wi-Fi 下打開 SentriPet App 一次，之後在外面也能看。")
                                      : L.T("要先打開「同一個 Wi-Fi 時直接傳」：手機只有在同一個 Wi-Fi 下才拿得到在外面用的通行證。");
                    warn = !S.PhoneLan;
                    break;
                case PhoneSync.RemoteState.Expired:
                    text = L.T("手機已超過 14 天沒有連上這台電腦的 Wi-Fi，在外面查看已暫停；讓手機連上同一個 Wi-Fi 一次即可恢復。");
                    warn = true;
                    break;
                default:
                    text = L.F("在外面也能看，有效到 {0}；手機每次連上同一個 Wi-Fi 都會再延長 14 天。", Fmt.When(phone.RemoteExpiresUtc));
                    var relay = phone.Relay;
                    if (relay != null && relay.LastError != null) { text += " " + L.F("中繼暫時連不上（{0}），稍後會再試。", relay.LastError); warn = true; }
                    break;
            }
            if (state != PhoneSync.RemoteState.NoRelay && !string.IsNullOrEmpty(ctl.PhoneRelayUrl)) text += "\n" + L.F("中繼：{0}", ctl.PhoneRelayUrl);
            var t = Txt(text, 12, warn ? Palette.Hex("#FCA5A5") : SubC, FontWeight.Normal);
            t.Margin = new Thickness(0, -4, 0, 10);
            t.Tag = "phone-remote";
            return t;
        }

        /// <summary>Shows the pairing QR code for three minutes (or hides it).</summary>
        void ToggleQr()
        {
            if (qrHost == null) return;
            if (qrHost.IsVisible) { HideQr(); return; }
            var phone = ctl.Phone;
            var now = DateTime.UtcNow;
            var lan = ctl.PhoneAddresses(now);
            string link = phone != null ? phone.Link(Environment.MachineName, lan) : null;
            if (link == null) return;
            var qr = QrCode.Encode(link);
            int quiet = 4, n = qr.Size + quiet * 2;
            var argb = new int[n * n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    int mx = x - quiet, my = y - quiet;
                    bool dark = mx >= 0 && my >= 0 && mx < qr.Size && my < qr.Size && qr[mx, my];
                    argb[y * n + x] = dark ? unchecked((int)0xFF101418) : unchecked((int)0xFFFFFFFF);
                }
            var image = new Image { Source = G.Pixels(n, n, argb), Width = 220, Height = 220, Stretch = Stretch.Uniform };
            RenderOptions.SetBitmapInterpolationMode(image, Avalonia.Media.Imaging.BitmapInterpolationMode.None);
            qrHost.Children.Clear();
            qrHost.Children.Add(new Border
            {
                Child = image, CornerRadius = new CornerRadius(10), ClipToBounds = true, HorizontalAlignment = HorizontalAlignment.Left,
                Background = Brushes.White, Tag = "phone-qr",
            });
            string where = lan.Count > 0 ? L.F("手機會到這些位址拿資料：{0}", string.Join(", ", lan))
                         : L.T("「同一個 Wi-Fi 時直接傳」沒有開啟，或找不到這台電腦的區網位址：手機目前收不到資料。");
            var info = Txt(where, 11.5, lan.Count > 0 ? SubC : Palette.Hex("#FCA5A5"), FontWeight.Normal);
            info.Margin = new Thickness(0, 8, 0, 0);
            qrHost.Children.Add(info);
            qrHost.IsVisible = true;
            qrButton.Content = L.T("隱藏 QR code");
            if (qrTimer == null)
            {
                qrTimer = new DispatcherTimer { Interval = TimeSpan.FromMinutes(3) };
                qrTimer.Tick += (s, e) => HideQr();
            }
            qrTimer.Stop();
            qrTimer.Start();
        }

        void HideQr()
        {
            if (qrTimer != null) qrTimer.Stop();
            if (qrHost == null) return;
            qrHost.Children.Clear();
            qrHost.IsVisible = false;
            if (qrButton != null) qrButton.Content = L.T("顯示 QR code");
        }

        /// <summary>The numbers for other programs (#22): usage.json, and the local web page for OBS.</summary>
        void BuildExport(StackPanel root)
        {
            var body = Section(root, L.T("給其他程式用"), L.T("把用量接到自己的腳本、Stream Deck 或直播畫面；只有這台電腦讀得到"));
            Row(body, L.T("輸出 usage.json"), L.T("在設定資料夾持續更新 usage.json：每個 AI 的剩餘 %、重置時間、是否正在工作"),
                Toggle(S.ExportUsage, v => { S.ExportUsage = v; ctl.ApplyExportSettings(); SaveSoon(); }));
            Row(body, L.T("直播畫面（OBS）"), L.T("在 OBS 加入「瀏覽器來源」並貼上下面的網址，就會出現透明背景的用量條；網址後面加上 ?view=pet 會改成顯示桌寵"),
                Toggle(S.UsageServer, v => { S.UsageServer = v; ctl.ApplyExportSettings(); SaveSoon(); ShowServer(); }));
            serverInfo = new StackPanel { Margin = new Thickness(0, -2, 0, 6) };
            body.Children.Add(serverInfo);
            ShowServer();
            body.Children.Add(new Border { Height = 1, Background = G.B(LineC) });
            var buttons = new WrapPanel { Margin = new Thickness(0, 12, 0, 4) };
            buttons.Children.Add(Btn(L.T("格式說明與範例"), () => Integration.OpenPath(UsageJsonDocs)));
            body.Children.Add(buttons);
        }

        /// <summary>The web page's address with copy / open buttons, or why it does not run.</summary>
        void ShowServer()
        {
            serverInfo.Children.Clear();
            serverInfo.IsVisible = S.UsageServer;
            if (!S.UsageServer) return;
            string url = ctl.UsageServerUrl;
            if (url == null)
            {
                serverInfo.Children.Add(Txt(L.F("連接埠 {0} 被別的程式用了：請把設定資料夾裡 settings.json 的 usagePort 改成別的數字，再重新打開這個開關", S.UsagePort),
                    12, Palette.Hex("#FCA5A5"), FontWeight.Normal));
                return;
            }
            var line = new WrapPanel();
            line.Children.Add(new TextBox { Text = url, IsReadOnly = true, Width = 220, Margin = new Thickness(0, 0, 8, 8), VerticalAlignment = VerticalAlignment.Top });
            line.Children.Add(Btn(L.T("複製網址"), () => { var c = Clipboard; if (c != null) c.SetTextAsync(url); }));
            line.Children.Add(Btn(L.T("在瀏覽器打開"), () => Integration.OpenPath(url)));
            serverInfo.Children.Add(line);
        }

        /// <summary>Quiet hours (#17): on/off, from–to and the weekdays they apply to.</summary>
        Control QuietHoursBox()
        {
            var box = new StackPanel { HorizontalAlignment = HorizontalAlignment.Right, MaxWidth = 250 };
            var details = new StackPanel { IsEnabled = S.QuietHours, Margin = new Thickness(0, 6, 0, 0) };
            var onOff = Toggle(S.QuietHours, v => { S.QuietHours = v; details.IsEnabled = v; SaveSoon(); });
            onOff.HorizontalAlignment = HorizontalAlignment.Right;
            box.Children.Add(onOff);

            var hint = Txt("", 11, Palette.Hex("#FCA5A5"), FontWeight.Normal);
            hint.IsVisible = false;
            var times = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            Func<string, Action<string>, TextBox> timeBox = (value, set) =>
            {
                var tb = new TextBox { Text = value, Width = 72, HorizontalContentAlignment = HorizontalAlignment.Center };
                tb.TextChanged += (s, e) =>
                {
                    TimeSpan t;
                    bool ok = Quiet.TryParseTime(tb.Text, out t);
                    if (ok)
                    {
                        set(t.Hours.ToString("00") + ":" + t.Minutes.ToString("00"));
                        SaveSoon();
                    }
                    hint.Text = L.T("時間看不懂，例如 22:00");
                    hint.IsVisible = !ok;
                };
                return tb;
            };
            times.Children.Add(timeBox(S.QuietFrom, v => S.QuietFrom = v));
            times.Children.Add(new TextBlock { Text = "–", Foreground = G.B(SubC), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 8, 0) });
            times.Children.Add(timeBox(S.QuietTo, v => S.QuietTo = v));
            details.Children.Add(times);

            // Monday first; each day on or off
            var days = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 6, -4, 0) };
            foreach (var d in new[] { 1, 2, 3, 4, 5, 6, 0 })
            {
                var day = (DayOfWeek)d;
                var chip = new Avalonia.Controls.Primitives.ToggleButton
                {
                    Content = Fmt.WeekDay(day), IsChecked = Quiet.DayOn(S, day), FontSize = 11.5,
                    Padding = new Thickness(7, 3), Margin = new Thickness(0, 0, 4, 4), CornerRadius = new CornerRadius(7),
                };
                chip.IsCheckedChanged += (s, e) =>
                {
                    string all = S.QuietDays ?? "0123456";
                    char c = (char)('0' + d);
                    all = chip.IsChecked == true ? (all.IndexOf(c) >= 0 ? all : all + c) : all.Replace(c.ToString(), "");
                    S.QuietDays = new string(all.OrderBy(x => x).ToArray());
                    SaveSoon();
                };
                days.Children.Add(chip);
            }
            details.Children.Add(days);
            details.Children.Add(hint);
            box.Children.Add(details);
            return box;
        }

        Button LanguageChip(string code, string label)
        {
            bool on = (S.Language ?? "auto") == code;
            var b = Btn((on ? "✓ " : "") + label, () => { if ((S.Language ?? "auto") != code) ctl.ChangeLanguage(code); });
            if (on) { b.Foreground = G.B(Accent); b.FontWeight = FontWeight.SemiBold; }
            return b;
        }

        void BuildGeneral(StackPanel root)
        {
            var body = Section(root, L.T("一般"), null);
            Row(body, L.LanguageLabel, L.T("選單、設定頁和桌寵說的話都會換成這個語言"), null);
            var langs = new WrapPanel { Margin = new Thickness(0, -2, 0, 6) };
            langs.Children.Add(LanguageChip("auto", L.T("自動（跟隨系統）")));
            foreach (var li in L.Languages) langs.Children.Add(LanguageChip(li.Code, li.Native));
            body.Children.Add(langs);
            Row(body, L.T("開機自動啟動"), Integration.AutostartHint, Toggle(S.AutoStart, v => { S.AutoStart = v; Integration.SetAutostart(v); SaveSoon(); }));
            var update = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            update.Children.Add(Btn(L.T("立即檢查"), ctl.CheckForUpdates));
            update.Children.Add(Toggle(S.CheckUpdates, v => { S.CheckUpdates = v; SaveSoon(); }));
            Row(body, L.T("自動檢查新版本"), L.F("每天向 GitHub 查一次有沒有新版本，並更新認得的 AI 工具清單；有新版本時會問你要不要更新（只送出查詢，不傳送任何用量資料）。目前是 {0} 版。", AppInfo.Version), update);
            var buttons = new WrapPanel { Margin = new Thickness(0, 12, 0, 4) };
            buttons.Children.Add(Btn(L.T("設定資料夾"), () => Integration.OpenPath(AppPaths.DataDir)));
            buttons.Children.Add(Btn(L.T("記錄檔"), () => Integration.OpenPath(Path.Combine(AppPaths.LogDir, "app.log"))));
            buttons.Children.Add(Btn(L.T("程式資料夾"), () => Integration.OpenPath(AppPaths.ExeDir)));
            body.Children.Add(new Border { Height = 1, Background = G.B(LineC) });
            body.Children.Add(buttons);
            var support = new WrapPanel { MaxWidth = 300 };
            support.Children.Add(Btn(L.T("用 PayPal 斗內"), () => Integration.OpenPath(AppInfo.Donate)));
            support.Children.Add(Btn(L.T("官方網站"), () => Integration.OpenPath(L.Current == "zh-TW" || L.Current == "zh-CN" ? AppInfo.Website + "zh-TW/" : AppInfo.Website)));
            support.Children.Add(Btn(L.T("到 GitHub 按星星"), () => Integration.OpenPath(AppInfo.Repository)));
            Row(body, L.T("支持 SentriPet"), L.T("SentriPet 免費開源。覺得好用的話，可以到 GitHub 按星星、分享給朋友，或用 PayPal 斗內支持開發（自願贊助，不提供商品或服務）。"), support);
            var about = Txt(L.T("資料來源：Claude 讀取桌面版自己記錄的用量，加上 Claude Code 的 token 數推算（重置時間為推算）；Codex 透過官方 codex app-server 即時查詢，並讀取本機對話紀錄；Copilot 讀取 CLI 的額度快取。本程式不讀取、也不傳送任何登入憑證；檢查新版本時只向 GitHub 查詢最新的版本號，不帶任何用量資料。"),
                11.5, SubC, FontWeight.Normal);
            about.Margin = new Thickness(0, 4, 0, 12);
            body.Children.Add(about);
        }
    }
}
