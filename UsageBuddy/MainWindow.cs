using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using SD = System.Drawing;
using WF = System.Windows.Forms;

namespace UsageBuddy
{
    /// <summary>桌面常駐的小人物視窗（透明、最上層、可拖曳）。</summary>
    public class MainWindow : Window
    {
        enum View { None, Menu, Panel, Settings }

        readonly AppSettings settings = AppSettings.Load();
        ProviderLimits claude, codex;
        AntigravityData ag;
        readonly DispatcherTimer agTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(15) };
        bool agReading;
        View view = View.None;
        string tab = "all";

        readonly ContentControl cardArea = new ContentControl { HorizontalAlignment = HorizontalAlignment.Right };
        readonly ContentControl hudArea = new ContentControl { HorizontalAlignment = HorizontalAlignment.Right };
        readonly ContentControl bubbleArea = new ContentControl { HorizontalAlignment = HorizontalAlignment.Right };
        readonly PalsLink pals = new PalsLink();
        readonly DispatcherTimer palsTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
        int bubbleToken;
        readonly ContentControl charHost = new ContentControl();
        readonly TextBlock statusText = Ui.T("", 11, Ui.B("#C3CAD6"));
        Border charBox;

        WF.NotifyIcon tray;
        readonly DispatcherTimer timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(15) };
        readonly Dictionary<string, bool> alerted = new Dictionary<string, bool>();
        Mood? lastMood;
        string lastAntenna;
        bool mouseDown, dragged;
        Point downPos;
        DetailsWindow details;
        bool uninstalled;

        // 自由走動
        readonly DispatcherTimer walkTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(33) };
        readonly Random rnd = new Random();
        int walkDir = -1;
        DateTime pauseUntil = DateTime.MinValue;
        DateTime nextDecision = DateTime.MinValue;

        // 自動更新重試、互動
        int failStreak;
        readonly DispatcherTimer lifeTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
        readonly DispatcherTimer fsTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        readonly DispatcherTimer updateTimer = new DispatcherTimer { Interval = TimeSpan.FromHours(6) };
        bool fsHidden;   // 因為全螢幕而暫時躲起來（不是使用者自己隱藏的）
        int lastChimeHour = -1;
        DateTime nextChat = DateTime.Now.AddMinutes(8);
        DateTime restUntil = DateTime.MinValue;
        readonly HashSet<string> predAlerted = new HashSet<string>();

        // 額度掉很快就跑步：每個額度記一個 10 分鐘內的起點
        readonly Dictionary<string, (DateTime t, double v)> dropAnchor = new Dictionary<string, (DateTime, double)>();
        DateTime runUntil = DateTime.MinValue;
        string trayLevel;
        static readonly string[] SizeNames = { "小", "中", "大" };
        static readonly (double w, double h)[] SizeDims = { (104, 125), (130, 156), (168, 202) };

        public MainWindow()
        {
            Title = "額度小幫手";
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            Topmost = true;
            ShowActivated = false;   // 從隱藏變成顯示時不要搶走你正在用的視窗的焦點
            ShowInTaskbar = false;
            ShowActivated = false;
            ResizeMode = ResizeMode.NoResize;
            Width = 400;   // 額度面板寬 380，要留邊界，不然右邊會被切掉
            Height = 640;
            FontFamily = Ui.Font;

            BuildLayout();
            PlaceWindow();
            BuildTray();

            SourceInitialized += (s, e) => MakeToolWindow();
            Deactivated += (s, e) => { if (view == View.Menu || view == View.Settings) SetView(View.None); };
            KeyDown += (s, e) => { if (e.Key == Key.Escape) SetView(View.None); };

            timer.Tick += async (s, e) => await RefreshAsync();
            timer.Start();
            walkTimer.Tick += (s, e) => WalkStep();
            walkTimer.Start();
            palsTimer.Tick += (s, e) => PalsStep();
            palsTimer.Start();
            lifeTimer.Tick += (s, e) => LifeStep();
            agTimer.Tick += async (s, e) => await RefreshAntigravityAsync();
            agTimer.Start();
            fsTimer.Tick += (s, e) => FullscreenStep();
            fsTimer.Start();
            updateTimer.Tick += async (s, e) => await CheckUpdateAsync();
            updateTimer.Start();
            lifeTimer.Start();
            Loaded += async (s, e) =>
            {
                await RefreshAsync();
                _ = RefreshAntigravityAsync();
                // 啟動時先更新一次 Claude 額度（自動更新有開、而且有裝 Claude Code）
                if (settings.ClaudeAutoMinutes > 0 && ClaudePoller.FindClaude() != null) MaybePingClaude(true);
                if (!settings.FirstRunDone) OpenWizard();
                // 啟動 1 分鐘後檢查一次新版本，之後每 6 小時一次
                var first = new DispatcherTimer { Interval = TimeSpan.FromMinutes(1) };
                first.Tick += async (s2, e2) => { first.Stop(); await CheckUpdateAsync(); };
                first.Start();
                var today = DateTime.Now;
                if (today.Month == 12 && (today.Day == 24 || today.Day == 25)) Say("聖誕快樂！今天也一起加油～", 5000);
                else if (today.Month == 1 && today.Day == 1) Say("新年快樂！今年也請多多指教～", 5000);
            };
        }

        // ---------------- 版面 ----------------

        void BuildLayout()
        {
            var stack = new StackPanel
            {
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Bottom,
                Margin = new Thickness(0, 0, 8, 8)
            };
            stack.Children.Add(cardArea);
            stack.Children.Add(hudArea);
            stack.Children.Add(bubbleArea);

            var bob = new TranslateTransform();
            charHost.RenderTransform = bob;
            charHost.HorizontalAlignment = HorizontalAlignment.Center;
            var anim = new DoubleAnimation(0, -3, TimeSpan.FromSeconds(1.6))
            {
                AutoReverse = true,
                RepeatBehavior = RepeatBehavior.Forever,
                EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut }
            };
            // 輕輕上下浮動只需要每秒 30 格就很順；透明視窗每一格都要重畫，降低格數可以明顯省 CPU
            Timeline.SetDesiredFrameRate(anim, 30);
            bob.BeginAnimation(TranslateTransform.YProperty, anim);

            var label = new Border
            {
                Child = statusText,
                Background = new SolidColorBrush(Color.FromArgb(110, 0, 0, 0)),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(8, 2, 8, 3),
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 2, 0, 0)
            };

            var inner = new StackPanel();
            inner.Children.Add(charHost);
            inner.Children.Add(label);

            charBox = new Border
            {
                Child = inner,
                Width = 136,
                HorizontalAlignment = HorizontalAlignment.Right,
                Background = new SolidColorBrush(Color.FromArgb(1, 0, 0, 0)),   // 幾乎透明，但點得到
                Cursor = Cursors.Hand,
                ToolTip = "點我開啟選單，按住可以拖曳"
            };
            charBox.MouseLeftButtonDown += CharDown;
            charBox.MouseMove += CharMove;
            charBox.MouseLeftButtonUp += CharUp;
            stack.Children.Add(charBox);

            Content = stack;
            UpdateCharacter();
        }

        void PlaceWindow()
        {
            var wa = SystemParameters.WorkArea;
            double left = wa.Right - Width, top = wa.Bottom - Height;
            if (settings.Left.HasValue && settings.Top.HasValue)
            {
                double l = settings.Left.Value, t = settings.Top.Value;
                bool inside = l > SystemParameters.VirtualScreenLeft - Width + 120
                              && l < SystemParameters.VirtualScreenLeft + SystemParameters.VirtualScreenWidth - 120
                              && t > SystemParameters.VirtualScreenTop - Height + 120
                              && t < SystemParameters.VirtualScreenTop + SystemParameters.VirtualScreenHeight - 100;
                if (inside) { left = l; top = t; }
            }
            Left = left;
            Top = top;
        }

        // ---------------- 拖曳 / 點擊 ----------------

        void CharDown(object s, MouseButtonEventArgs e)
        {
            if (e.ClickCount == 2)   // 點兩下：換一句話
            {
                mouseDown = false;
                SetView(View.None);
                (charHost.Content as ICharacter)?.Jump();
                Say(Lines.Poke(rnd), 3500);
                e.Handled = true;
                return;
            }
            mouseDown = true;
            dragged = false;
            downPos = e.GetPosition(this);
            charBox.CaptureMouse();
            e.Handled = true;
        }

        void CharMove(object s, MouseEventArgs e)
        {
            if (!mouseDown || e.LeftButton != MouseButtonState.Pressed) return;
            var p = e.GetPosition(this);
            if (Math.Abs(p.X - downPos.X) + Math.Abs(p.Y - downPos.Y) < 6) return;
            dragged = true;
            mouseDown = false;
            charBox.ReleaseMouseCapture();
            try { DragMove(); } catch { }
            settings.Left = Left;
            settings.Top = Top;
            settings.Save();
        }

        void CharUp(object s, MouseButtonEventArgs e)
        {
            if (mouseDown && !dragged)
            {
                (charHost.Content as ICharacter)?.Jump();
                Activate();
                bool opening = view != View.Menu;
                SetView(opening ? View.Menu : View.None);
                if (opening) bubbleArea.Content = null;   // 開選單時先收起對話泡泡，騰出空間（額度請看「額度總覽」）
            }
            mouseDown = false;
            charBox.ReleaseMouseCapture();
            e.Handled = true;
        }

        // ---------------- 畫面切換 ----------------

        void SetView(View v)
        {
            view = v;
            RebuildCards();
        }

        void RebuildCards()
        {
            UIElement card = view switch
            {
                View.Menu => BuildMenu(),
                View.Panel => BuildPanel(),
                View.Settings => BuildSettings(),
                _ => null
            };
            // 選單、設定、面板太長時可以捲動，不會把上面的選項擠出視窗外
            double room = Height - (charBox?.ActualHeight > 0 ? charBox.ActualHeight : 220) - 24;
            var scroll = card == null ? null : new ScrollViewer
            {
                Content = card,
                MaxHeight = Math.Max(200, room),
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                Background = Brushes.Transparent
            };
            // 額度面板固定高度：切換「全部 / Claude / Codex / AGV」分頁時，視窗大小不會跳來跳去
            if (scroll != null && view == View.Panel)
            {
                scroll.Height = scroll.MaxHeight;
                if (card is FrameworkElement fe) fe.MinHeight = scroll.MaxHeight;   // 卡片底色也填滿，看起來大小一致
            }
            cardArea.Content = scroll;
            // 常駐額度條只在沒開選單時顯示（開著選單時會把選單擠出去）
            hudArea.Content = settings.Pinned && view == View.None ? BuildHud() : null;
        }

        UIElement BuildMenu()
        {
            var card = Ui.CardBorderBox(240);
            card.Padding = new Thickness(6);
            var sp = new StackPanel();
            if (UpdateChecker.HasNewer)
                sp.Children.Add(Ui.MenuRow("🎉 有新版本 " + UpdateChecker.LatestTag + "，點我下載", OpenUpdatePage, null, null, Ui.Green));
            sp.Children.Add(Ui.MenuRow("額度總覽", () => ShowPanel("all"), Ui.Icon("M4,20 V10 M10,20 V4 M16,20 V13 M22,20 H2")));
            sp.Children.Add(Ui.MenuRow("只看 Claude", () => ShowPanel("claude"), Ui.Dot(Ui.ClaudeDot)));
            sp.Children.Add(Ui.MenuRow("只看 ChatGPT/Codex", () => ShowPanel("codex"), Ui.Dot(Ui.CodexDot)));
            sp.Children.Add(Ui.MenuRow("只看 AGV（Antigravity）", () => ShowPanel("ag"), Ui.Dot(Ui.GeminiDot)));
            sp.Children.Add(Ui.Divider());
            sp.Children.Add(Ui.MenuRow("常駐顯示額度", TogglePin, Ui.Icon("M12,17 V22 M5,17 H19 L17,13 V4 H7 V13 Z"), Ui.Toggle(settings.Pinned)));
            sp.Children.Add(Ui.MenuRow("自由走動", ToggleWalk, Ui.Icon("M4,20 L8,13 L12,16 L16,8 L20,4", Ui.Text), Ui.Toggle(settings.Walk)));
            sp.Children.Add(Ui.MenuRow("詳細用量（每日 token）", OpenDetails, Ui.Icon("M3,3 V21 H21 M7,14 L11,10 L15,13 L20,7", Ui.Sub), null, Ui.Sub));
            sp.Children.Add(Ui.MenuRow("設定", () => SetView(View.Settings), Ui.Icon("M12,2 V5 M12,19 V22 M2,12 H5 M19,12 H22 M5,5 L7,7 M17,17 L19,19 M5,19 L7,17 M17,7 L19,5 M9,12 A3,3 0 1 1 15,12 A3,3 0 1 1 9,12", Ui.Sub), null, Ui.Sub));
            sp.Children.Add(Ui.MenuRow("結束", ExitApp, Ui.Icon("M6,6 L18,18 M18,6 L6,18", Ui.Sub), null, Ui.Sub));
            card.Child = sp;
            return card;
        }

        void ShowPanel(string t)
        {
            tab = t;
            SetView(View.Panel);
        }

        UIElement BuildPanel()
        {
            var card = Ui.CardBorderBox(380);
            var sp = new StackPanel();

            var head = new DockPanel { LastChildFill = false, Margin = new Thickness(0, 0, 0, 6) };
            head.Children.Add(Ui.T("額度", 16, Ui.Text, FontWeights.Bold));
            var right = new StackPanel { Orientation = Orientation.Horizontal };
            foreach (var (id, label) in new[] { ("all", "全部"), ("claude", "Claude"), ("codex", "ChatGPT"), ("ag", "AGV") })
            {
                bool on = tab == id;
                var b = new Border
                {
                    Child = Ui.T(label, 12, on ? Brushes.White : Ui.Sub),
                    Background = on ? Ui.B("#343C4C") : Brushes.Transparent,
                    CornerRadius = new CornerRadius(6),
                    Padding = new Thickness(9, 4, 9, 5),
                    Margin = new Thickness(2, 0, 0, 0),
                    Cursor = Cursors.Hand
                };
                var capture = id;
                b.MouseLeftButtonUp += (s, e) => { e.Handled = true; ShowPanel(capture); };
                right.Children.Add(b);
            }
            bool anyBusy = ClaudePoller.Running || CodexPoller.Running || AgvPoller.Running;
            var refreshAll = Ui.T("↻", 16, anyBusy ? Ui.Dim : Ui.B("#8AB4FF"), FontWeights.Bold);
            refreshAll.Margin = new Thickness(8, 0, 0, 0);
            refreshAll.VerticalAlignment = VerticalAlignment.Center;
            refreshAll.ToolTip = anyBusy ? "更新中…" : "全部立即更新（Claude、ChatGPT/Codex、AGV，會用掉一點點額度）";
            if (!anyBusy)
            {
                refreshAll.Cursor = Cursors.Hand;
                refreshAll.MouseLeftButtonUp += (s, e) => { e.Handled = true; RefreshAllNow(); };
            }
            right.Children.Add(refreshAll);
            var close = new Border { Child = Ui.Icon("M6,6 L18,18 M18,6 L6,18", Ui.Dim), Width = 28, Height = 26, Padding = new Thickness(6), Cursor = Cursors.Hand, Background = Brushes.Transparent, Margin = new Thickness(4, 0, 0, 0) };
            close.MouseLeftButtonUp += (s, e) => { e.Handled = true; SetView(View.None); };
            right.Children.Add(close);
            DockPanel.SetDock(right, Dock.Right);
            head.Children.Add(right);
            sp.Children.Add(head);

            if (tab == "all" || tab == "claude")
                sp.Children.Add(Group("Claude", Ui.ClaudeDot, claude,
                    ClaudePoller.FindClaude() == null
                        ? "尚無資料：需要安裝 Claude Code（終端機版），請看 README。"
                        : "尚無資料：按右上角的 ↻，或在 Claude Code 送出一則訊息。",
                    () => MaybePingClaude(true)));
            if (tab == "all" || tab == "codex")
                sp.Children.Add(Group("ChatGPT/Codex", Ui.CodexDot, codex,
                    "尚無資料：用 Codex（App、CLI 或擴充套件）送出一則訊息。12 月起 ChatGPT 聊天和 Codex 共用這份額度。",
                    () => MaybePingCodex(true), "codex"));
            if (tab == "all" || tab == "ag")
            {
                string agHint = "尚無資料：" + (string.IsNullOrEmpty(AntigravityReader.LastStatus) ? "讀取中…" : AntigravityReader.LastStatus)
                                + "。資料來自 Antigravity CLI（agy），用 agy 時會即時更新，也會每 30 分鐘自動查詢。";
                sp.Children.Add(Group("AGV Gemini", Ui.GeminiDot, ag?.Gemini, agHint, null, "ag-gemini"));
                sp.Children.Add(Group("AGV Claude/GPT", Ui.AgClaudeDot, ag?.Claude, agHint, null, "ag-claude"));
                if (ag?.Argon != null)
                    sp.Children.Add(Group("AGV Argon", Ui.ArgonDot, ag.Argon, agHint, null, "ag-argon"));
                if (ag?.Buckets != null && ag.Buckets.Count > 0)
                {
                    var raw = new StackPanel { Margin = new Thickness(0, 6, 0, 4) };
                    raw.Children.Add(new TextBlock { Text = "agy 回報的每一個額度項目", FontSize = 12, FontWeight = FontWeights.SemiBold, Foreground = Ui.Sub, FontFamily = Ui.Font, Margin = new Thickness(0, 0, 0, 2) });
                    foreach (var b in ag.Buckets)
                    {
                        string reset = b.W.ResetsAt == null ? "還沒開始計時" : Ui.ResetText(b.W);
                        raw.Children.Add(new TextBlock
                        {
                            Text = b.Name + "（" + b.Id + "）：剩 " + Math.Round(b.W.Remaining) + "%　" + reset,
                            FontSize = 11.5, Foreground = Ui.Dim, FontFamily = Ui.Font, TextWrapping = TextWrapping.Wrap
                        });
                    }
                    sp.Children.Add(raw);
                }
                if (ag?.CreditsAvailable != null)
                {
                    string credits = "AGV AI 點數：剩 " + ag.CreditsAvailable.Value.ToString("N0")
                                     + (ag.CreditsMonthly is double m && m > 0 ? " / " + m.ToString("N0") + "（" + Math.Round(ag.CreditsAvailable.Value / m * 100) + "%）" : "");
                    sp.Children.Add(new TextBlock { Text = credits, FontSize = 12, Foreground = Ui.Sub, FontFamily = Ui.Font, Margin = new Thickness(0, 2, 0, 4) });
                }
            }

            var pin = Ui.MenuRow("常駐顯示在人物旁邊", TogglePin, null, Ui.Toggle(settings.Pinned));
            pin.Background = Ui.B("#262C38");
            pin.MouseLeave += (s, e) => pin.Background = Ui.B("#262C38");
            pin.Margin = new Thickness(0, 8, 0, 0);
            sp.Children.Add(pin);

            card.Child = sp;
            return card;
        }

        UIElement Group(string name, Brush dot, ProviderLimits p, string hint, Action refresh = null, string provider = null)
        {
            var sp = new StackPanel { Margin = new Thickness(0, 6, 0, 4) };
            var head = new DockPanel { LastChildFill = false };
            var left = new StackPanel { Orientation = Orientation.Horizontal };
            left.Children.Add(Ui.Dot(dot));
            left.Children.Add(Ui.T(name, 13, Ui.Text, FontWeights.SemiBold));
            head.Children.Add(left);
            var right = new StackPanel { Orientation = Orientation.Horizontal };
            if (p != null) right.Children.Add(Ui.T("資料時間：" + Ui.Ago(p.CapturedAt), 11, Ui.Dim));
            bool isCodex = provider == "codex";
            bool busy = isCodex ? CodexPoller.Running : ClaudePoller.Running;
            if (refresh != null && (isCodex ? CliTools.FindCodex() != null : ClaudePoller.FindClaude() != null))
            {
                var btn = Ui.T("↻", 15, busy ? Ui.Dim : Ui.B("#8AB4FF"), FontWeights.Bold);
                btn.Margin = new Thickness(8, -2, 0, 0);
                btn.ToolTip = busy ? "更新中…" : "立即更新（會用掉一點點額度）";
                if (!busy)
                {
                    btn.Cursor = Cursors.Hand;
                    btn.MouseLeftButtonUp += (s, e) => { e.Handled = true; refresh(); };
                }
                right.Children.Add(btn);
            }
            DockPanel.SetDock(right, Dock.Right);
            head.Children.Add(right);
            sp.Children.Add(head);
            if (refresh != null && !ClaudePoller.Running && ClaudePoller.LastResult != "" && ClaudePoller.LastResult != "OK")
                sp.Children.Add(new TextBlock { Text = "上次自動更新：" + ClaudePoller.LastResult, FontSize = 11, Foreground = Ui.Amber, FontFamily = Ui.Font, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0) });

            if (p == null)
                sp.Children.Add(new TextBlock { Text = hint, FontSize = 12, Foreground = Ui.Dim, FontFamily = Ui.Font, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 2) });
            else
            {
                var prov = provider ?? name.ToLowerInvariant();
                if (p.FiveHour != null || p.Week == null)
                {
                    sp.Children.Add(Ui.Bar("5h", p.FiveHour, false));
                    AddPrediction(sp, History.Predict(prov, p.FiveHour, true, p.CapturedAt));
                }
                sp.Children.Add(Ui.Bar("Week", p.Week, false));
                AddPrediction(sp, History.Predict(prov, p.Week, false, p.CapturedAt));
                var spark = Sparkline(prov, dot);
                if (spark != null) sp.Children.Add(spark);
            }
            return sp;
        }

        static void AddPrediction(StackPanel sp, History.Prediction pr)
        {
            if (pr == null) return;
            var color = !pr.RunsOut ? Ui.B("#6FBF95") : pr.Eta.TotalHours < 1 ? Ui.Red : Ui.Amber;
            sp.Children.Add(new TextBlock
            {
                Text = (pr.RunsOut ? "⚠ " : "") + pr.Text, FontSize = 11, Foreground = color,
                FontFamily = Ui.Font, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 1, 0, 4)
            });
        }

        /// <summary>近 12 小時，5 小時額度剩餘 % 的小折線圖。</summary>
        static UIElement Sparkline(string provider, Brush color)
        {
            var pts = History.FiveHourSeries(provider, 12);
            if (pts.Count < 3) return null;
            const double W = 300, H = 30;
            long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds(), start = now - 12 * 3600;
            var line = new System.Windows.Shapes.Polyline { Stroke = color, StrokeThickness = 1.6, StrokeLineJoin = PenLineJoin.Round };
            foreach (var (t, rem) in pts)
                line.Points.Add(new Point((t - start) / (double)(now - start) * W, H - 2 - rem / 100 * (H - 4)));
            var canvas = new Canvas { Width = W, Height = H, Background = Ui.B("#232A36"), Margin = new Thickness(0, 2, 0, 0) };
            canvas.Children.Add(line);
            var box = new StackPanel { Margin = new Thickness(0, 4, 0, 0) };
            box.Children.Add(new TextBlock { Text = "近 12 小時 · 5 小時額度剩餘", FontSize = 10.5, Foreground = Ui.Dim, FontFamily = Ui.Font });
            box.Children.Add(canvas);
            return box;
        }

        bool IsQuiet(DateTime t)
        {
            int s = settings.QuietStart, e = settings.QuietEnd, h = t.Hour;
            if (s < 0 || e < 0 || s == e) return false;
            return s < e ? h >= s && h < e : h >= s || h < e;
        }

        /// <summary>每 5 秒：休息結束、整點報時、偶爾閒聊或坐下休息。</summary>
        void LifeStep()
        {
            if (!IsVisible) return;
            var now = DateTime.Now;
            var cv = charHost.Content as ICharacter;
            if (restUntil != DateTime.MinValue && now >= restUntil) { restUntil = DateTime.MinValue; cv?.Rest(false); }
            if (!settings.Chatter || view != View.None || mouseDown || restUntil != DateTime.MinValue) return;
            bool quiet = IsQuiet(now);

            if (now.Minute == 0 && now.Hour != lastChimeHour)
            {
                lastChimeHour = now.Hour;
                if (!quiet)
                {
                    cv?.Jump();
                    var rems = AllRemaining().ToList();
                    Say(Lines.Chime(now, rems.Count > 0 ? rems.Min() : (double?)null), 5000);
                }
                return;
            }

            if (now >= nextChat)
            {
                nextChat = now.AddMinutes(10 + rnd.NextDouble() * 10);
                if (quiet) return;
                if (lastMood != Mood.Sleep && rnd.NextDouble() < .35)
                {
                    restUntil = now.AddSeconds(10 + rnd.Next(8));
                    pauseUntil = restUntil;
                    cv?.Rest(true);
                    Say("走累了，坐下來休息一下～", 3500);
                }
                else Say(Lines.Idle(now, lastMood, rnd), 4500);
            }
        }

        UIElement BuildHud()
        {
            var card = Ui.CardBorderBox(220);
            card.Background = new SolidColorBrush(Color.FromArgb(225, 18, 22, 30));
            card.Padding = new Thickness(12, 8, 12, 10);
            var sp = new StackPanel();
            if (claude == null && codex == null && ag == null)
                sp.Children.Add(Ui.T("尚無額度資料", 12, Ui.Dim));
            else
            {
                sp.Children.Add(Ui.Bar("Claude 5h", claude?.FiveHour, true));
                sp.Children.Add(Ui.Bar("Claude Week", claude?.Week, true));
                sp.Children.Add(Ui.Bar("ChatGPT/Codex 5h", codex?.FiveHour, true));
                sp.Children.Add(Ui.Bar("ChatGPT/Codex Week", codex?.Week, true));
                if (ag?.Gemini != null)
                {
                    sp.Children.Add(Ui.Bar("AGV Gemini 5h", ag.Gemini.FiveHour, true));
                    sp.Children.Add(Ui.Bar("AGV Gemini Week", ag.Gemini.Week, true));
                }
                if (ag?.Claude != null)
                {
                    sp.Children.Add(Ui.Bar("AGV Claude/GPT 5h", ag.Claude.FiveHour, true));
                    sp.Children.Add(Ui.Bar("AGV Claude/GPT Week", ag.Claude.Week, true));
                }
                if (ag?.Argon != null) sp.Children.Add(Ui.Bar("AGV Argon Week", ag.Argon.Week, true));
            }
            card.Child = sp;
            card.Cursor = Cursors.Hand;
            card.ToolTip = "點一下看詳細額度";
            card.MouseLeftButtonUp += (s, e) => { e.Handled = true; Activate(); ShowPanel("all"); };
            return card;
        }

        UIElement BuildSettings()
        {
            var card = Ui.CardBorderBox(290);
            card.Padding = new Thickness(6);
            var sp = new StackPanel();
            var title = Ui.T("設定　v" + ErrorLog.Version, 15, Ui.Text, FontWeights.Bold);
            title.Margin = new Thickness(12, 8, 12, 6);
            sp.Children.Add(title);

            sp.Children.Add(Ui.MenuRow("開機自動啟動", () => { AutoStart.Set(!AutoStart.IsOn()); RebuildCards(); }, null, Ui.Toggle(AutoStart.IsOn())));
            sp.Children.Add(Ui.MenuRow("人物大小：" + SizeNames[Math.Clamp(settings.Size, 0, 2)], () => SetSize((settings.Size + 1) % 3), null, Ui.T("切換", 12, Ui.Dim)));
            sp.Children.Add(Ui.MenuRow("額度低於 20% 時通知", () => { settings.Notify = !settings.Notify; settings.Save(); RebuildCards(); }, null, Ui.Toggle(settings.Notify)));
            sp.Children.Add(Ui.Divider());

            bool autoOn = settings.ClaudeAutoMinutes > 0;
            sp.Children.Add(Ui.MenuRow("Claude 每 30 分鐘自動更新", () =>
            {
                settings.ClaudeAutoMinutes = settings.ClaudeAutoMinutes > 0 ? 0 : 30;
                settings.Save();
                RebuildCards();
                if (settings.ClaudeAutoMinutes > 0) MaybePingClaude(true);   // 打開時先跑一次
            }, null, Ui.Toggle(autoOn)));
            sp.Children.Add(Ui.MenuRow("ChatGPT/Codex 每 30 分鐘自動更新", () =>
            {
                settings.CodexAutoMin = settings.CodexAutoMin > 0 ? 0 : 30;
                settings.Save();
                RebuildCards();
                if (settings.CodexAutoMin > 0) MaybePingCodex(true);
            }, null, Ui.Toggle(settings.CodexAutoMin > 0)));
            sp.Children.Add(Ui.MenuRow("AGV 每 30 分鐘自動更新", () =>
            {
                settings.AgvAutoMin = settings.AgvAutoMin > 0 ? 0 : 30;
                settings.Save();
                RebuildCards();
                if (settings.AgvAutoMin > 0) MaybePingAgv(true);
            }, null, Ui.Toggle(settings.AgvAutoMin > 0)));
            (int s, int e)[] quietPresets = { (-1, -1), (0, 6), (1, 7), (2, 8), (23, 7) };
            string quietLabel = settings.QuietStart < 0 ? "關閉" : settings.QuietStart.ToString("00") + ":00–" + settings.QuietEnd.ToString("00") + ":00";
            sp.Children.Add(Ui.MenuRow("夜間暫停自動更新：" + quietLabel, () =>
            {
                int i = Array.FindIndex(quietPresets, q => q.s == settings.QuietStart && q.e == settings.QuietEnd);
                var next = quietPresets[(i + 1) % quietPresets.Length];
                settings.QuietStart = next.s;
                settings.QuietEnd = next.e;
                settings.Save();
                RebuildCards();
            }, null, Ui.T("切換", 12, Ui.Dim)));
            sp.Children.Add(Ui.MenuRow("全螢幕時自動躲起來", () => { settings.HideFullscreen = !settings.HideFullscreen; settings.Save(); RebuildCards(); }, null, Ui.Toggle(settings.HideFullscreen)));
            sp.Children.Add(Ui.MenuRow("自動檢查新版本", () =>
            {
                settings.UpdateCheck = !settings.UpdateCheck;
                settings.Save();
                RebuildCards();
                if (settings.UpdateCheck) _ = CheckUpdateAsync();
            }, null, Ui.Toggle(settings.UpdateCheck)));
            sp.Children.Add(Ui.MenuRow("閒聊與整點報時", () => { settings.Chatter = !settings.Chatter; settings.Save(); RebuildCards(); }, null, Ui.Toggle(settings.Chatter)));
            bool configured = ClaudeSetup.IsConfigured();
            sp.Children.Add(Ui.MenuRow(configured ? "Claude Code 狀態列：已設定 ✓" : "設定 Claude Code 狀態列",
                () => { ClaudeSetup.Run(); RebuildCards(); }, null, null, configured ? Ui.Green : Ui.Text));
            bool agyConfigured = AgySetup.IsConfigured();
            if (agyConfigured || CliTools.FindAgy() != null)
                sp.Children.Add(Ui.MenuRow(agyConfigured ? "agy 狀態列（AGV 額度）：已設定 ✓" : "設定 agy 狀態列（AGV 額度）",
                    () => { AgySetup.Run(); RebuildCards(); }, null, null, agyConfigured ? Ui.Green : Ui.Text));
            sp.Children.Add(Ui.MenuRow(Skins.Available ? "自訂角色圖片：使用中" : "自訂角色圖片", () =>
            {
                var dir = Skins.EnsureFolder();
                Process.Start(new ProcessStartInfo("explorer.exe", "\"" + dir + "\"") { UseShellExecute = true });
            }));
            sp.Children.Add(Ui.MenuRow("設定導覽", () => { SetView(View.None); OpenWizard(); }));
            sp.Children.Add(Ui.MenuRow("開啟資料資料夾", () => Process.Start(new ProcessStartInfo("explorer.exe", "\"" + AppPaths.DataDir + "\"") { UseShellExecute = true })));
            sp.Children.Add(Ui.Divider());
            sp.Children.Add(Ui.MenuRow("解除安裝 / 還原所有設定", RunUninstall, Ui.Icon("M4,7 H20 M9,7 V4 H15 V7 M6,7 L7,20 H17 L18,7", Ui.Red), null, Ui.Red));
            sp.Children.Add(Ui.Divider());
            sp.Children.Add(Ui.MenuRow("返回", () => SetView(View.Menu), Ui.Icon("M15,6 L9,12 L15,18", Ui.Sub), null, Ui.Sub));
            card.Child = sp;
            return card;
        }

        // ---------------- 動作 ----------------

        void TogglePin()
        {
            settings.Pinned = !settings.Pinned;
            settings.Save();
            if (view == View.Menu) view = View.None;
            RebuildCards();
        }

        // ---------------- 桌面好朋友 / 對話泡泡 ----------------

        /// <summary>報自己的位置；有其他小人物（例如小晶）跟小額打招呼時，停下來回話。</summary>
        void PalsStep()
        {
            if (!IsLoaded || !IsVisible) return;
            try
            {
                var dpi = VisualTreeHelper.GetDpi(this);
                var p = charBox.PointToScreen(new Point(0, 0));
                double w = charBox.ActualWidth * dpi.DpiScaleX, h = charBox.ActualHeight * dpi.DpiScaleY;
                var rems = AllRemaining().ToList();
                bool free = view == View.None && !mouseDown;
                pals.Write(p.X, p.Y, w, h, free, rems.Count > 0 ? rems.Min() : (double?)null, lastMood?.ToString() ?? "Waiting");

                var g = pals.PollGreeting();
                if (g.HasValue)
                {
                    var (reply, from, cx) = g.Value;
                    double myCx = p.X + w / 2;
                    walkDir = cx >= myCx ? -1 : 1;              // 聊完往反方向走開
                    pauseUntil = DateTime.Now.AddSeconds(4.5);  // 先停下來聊天
                    (charHost.Content as ICharacter)?.SetWalking(false, 0);
                    var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1300) };
                    t.Tick += (s, e) =>
                    {
                        t.Stop();
                        (charHost.Content as ICharacter)?.Act("wave", 2.6);
                        Say(reply, 3500);
                    };
                    t.Start();
                }
            }
            catch { }
        }

        /// <summary>小額頭上的對話泡泡。</summary>
        public void Say(string text, int ms)
        {
            int token = ++bubbleToken;
            var tb = new TextBlock
            {
                Text = text, FontFamily = Ui.Font, FontSize = 12.5,
                Foreground = Ui.B("#3B2F1E"), TextWrapping = TextWrapping.Wrap, MaxWidth = 220
            };
            bubbleArea.Content = new Border
            {
                Child = tb,
                Background = Ui.B("#FFFBEA"),
                BorderBrush = Ui.B("#E0C98A"),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(10, 6, 10, 7),
                Margin = new Thickness(0, 0, 6, 2),
                HorizontalAlignment = HorizontalAlignment.Right
            };
            var hide = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(ms) };
            hide.Tick += (s, e) => { hide.Stop(); if (token == bubbleToken) bubbleArea.Content = null; };
            hide.Start();
        }

        SetupWizard wizard;

        void OpenWizard()
        {
            if (wizard != null && wizard.IsLoaded) { wizard.Activate(); return; }
            wizard = new SetupWizard(settings, () => MaybePingClaude(true));
            wizard.Closed += (s, e) => { UpdateCharacter(); RebuildCards(); };
            wizard.Show();
        }

        static readonly TimeSpan WalkTick = TimeSpan.FromMilliseconds(33), IdleWalkTick = TimeSpan.FromMilliseconds(500);

        void ToggleWalk()
        {
            settings.Walk = !settings.Walk;
            settings.Save();
            SetView(View.None);
        }

        /// <summary>沿著螢幕底部左右走，偶爾停下來；開著選單、拖曳中或睡著時不走。</summary>
        void WalkStep()
        {
            var cv = charHost.Content as ICharacter;
            if (!settings.Walk || view != View.None || mouseDown || !IsVisible || lastMood == Mood.Sleep)
            {
                cv?.SetWalking(false, 0);
                // 沒在走路時不用每秒檢查 30 次，改成每 0.5 秒看一下就好（省電）
                if (walkTimer.Interval != IdleWalkTick) walkTimer.Interval = IdleWalkTick;
                return;
            }
            if (walkTimer.Interval != WalkTick) walkTimer.Interval = WalkTick;
            var now = DateTime.Now;
            if (now < pauseUntil) { cv?.SetWalking(false, 0); return; }
            if (now >= nextDecision)
            {
                nextDecision = now.AddSeconds(3 + rnd.NextDouble() * 5);
                if (rnd.NextDouble() < .35) { pauseUntil = now.AddSeconds(1.5 + rnd.NextDouble() * 3); cv?.SetWalking(false, 0); return; }
                if (rnd.NextDouble() < .3) walkDir = -walkDir;
            }
            bool run = now < runUntil;
            cv?.SetWalking(true, walkDir);
            cv?.SetRun(run);

            double speed = lastMood == Mood.Happy ? 1.6 : lastMood == Mood.Tired ? .7 : 1.1;
            if (run) speed = 3.2;
            var area = CurrentWorkArea();
            double minLeft = area.Left - (Width - 8 - 230);
            double maxLeft = area.Right - Width;
            double nl = Left + walkDir * speed;
            if (nl <= minLeft) { nl = minLeft; walkDir = 1; }
            else if (nl >= maxLeft) { nl = maxLeft; walkDir = -1; }
            Left = nl;
        }

        /// <summary>小人物所在那個螢幕的可用範圍（換算成 WPF 單位，支援多螢幕和縮放）。</summary>
        Rect CurrentWorkArea()
        {
            try
            {
                var dpi = VisualTreeHelper.GetDpi(this);
                var pt = new SD.Point((int)((Left + Width - 70) * dpi.DpiScaleX), (int)((Top + Height - 70) * dpi.DpiScaleY));
                var wa = WF.Screen.FromPoint(pt).WorkingArea;
                return new Rect(wa.Left / dpi.DpiScaleX, wa.Top / dpi.DpiScaleY, wa.Width / dpi.DpiScaleX, wa.Height / dpi.DpiScaleY);
            }
            catch { return SystemParameters.WorkArea; }
        }

        void OpenDetails()
        {
            SetView(View.None);
            if (details != null && details.IsLoaded) { details.Activate(); return; }
            details = new DetailsWindow();
            details.Show();
        }

        void RunUninstall()
        {
            SetView(View.None);
            if (!Uninstaller.Run()) return;
            uninstalled = true;
            ExitApp();
        }

        void ExitApp()
        {
            try { timer.Stop(); palsTimer.Stop(); pals.Remove(); tray.Visible = false; tray.Dispose(); } catch { }
            if (!uninstalled) { settings.Left = Left; settings.Top = Top; settings.Save(); }
            Application.Current.Shutdown();
        }

        // ---------------- 資料更新 ----------------

        /// <summary>讀 agy 狀態列存下來的 Antigravity 額度（每 15 秒看一次檔案）。</summary>
        async Task RefreshAntigravityAsync()
        {
            if (agReading) return;
            agReading = true;
            try
            {
                var d = await Task.Run(() => AntigravityReader.Read());
                if (d != null)
                {
                    ag = d;
                    History.Add("ag-gemini", ag.Gemini);
                    History.Add("ag-claude", ag.Claude);
                    History.Add("ag-argon", ag.Argon);
                    UpdateCharacter();
                    if (view != View.Menu) RebuildCards();
                    CheckAlerts();
                }
                else if (view == View.Panel) RebuildCards();
            }
            finally { agReading = false; }
        }

        async Task RefreshAsync()
        {
            var (c, x) = await Task.Run(() => (LimitsReader.ReadClaude(), LimitsReader.ReadCodex()));
            claude = c;
            codex = x;
            History.Add("claude", claude);
            History.Add("codex", codex);
            UpdateCharacter();
            if (view != View.Menu) RebuildCards();
            CheckAlerts();
            MaybePingClaude(false);
            MaybePingCodex(false);
            MaybePingAgv(false);
        }

        int agvFailStreak;

        /// <summary>AGV 資料太舊時，在背景用 agy -p 問一句，拿最新額度（也抓得到 Antigravity 視窗版用掉的）。</summary>
        async void MaybePingAgv(bool force)
        {
            if (AgvPoller.Running) return;
            if (!force)
            {
                int m = settings.AgvAutoMin;
                if (m <= 0) return;
                long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
                // 用檔案時間判斷：啟動時資料還沒讀進來，也不會白白多問一次
                var agFile = System.IO.Path.Combine(AppPaths.DataDir, "limits-agv.json");
                bool stale = !System.IO.File.Exists(agFile) || (DateTime.UtcNow - System.IO.File.GetLastWriteTimeUtc(agFile)).TotalMinutes >= m;
                double wait = agvFailStreak == 1 ? 5 : m;
                bool cooled = (DateTime.Now - AgvPoller.LastAttempt).TotalMinutes >= wait;
                if (!stale || !cooled || IsQuiet(DateTime.Now) || CliTools.FindAgy() == null) return;
            }
            if (view == View.Panel) RebuildCards();
            bool ok = await AgvPoller.PingAsync();
            agvFailStreak = ok ? 0 : agvFailStreak + 1;
            await RefreshAntigravityAsync();
            if (view == View.Panel) RebuildCards();
        }

        /// <summary>面板右上角的 ↻：三家一起立即更新。</summary>
        void RefreshAllNow()
        {
            if (ClaudePoller.FindClaude() != null) MaybePingClaude(true);
            if (CliTools.FindCodex() != null) MaybePingCodex(true);
            if (CliTools.FindAgy() != null) MaybePingAgv(true);
            Say("全部重新查詢中，等我一下～", 3000);
            RebuildCards();
        }

        int codexFailStreak;

        /// <summary>
        /// 開了「ChatGPT/Codex 自動更新」而且資料太舊時，在背景叫 Codex CLI 回答一次。
        /// 這樣在網頁、手機或別台電腦用掉的 ChatGPT/Codex 額度也抓得到。
        /// </summary>
        async void MaybePingCodex(bool force)
        {
            if (CodexPoller.Running) return;
            if (!force)
            {
                int m = settings.CodexAutoMin;
                if (m <= 0) return;
                long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
                bool stale = codex == null || now - codex.CapturedAt >= m * 60;
                double wait = codexFailStreak == 1 ? 5 : m;
                bool cooled = (DateTime.Now - CodexPoller.LastAttempt).TotalMinutes >= wait;
                if (!stale || !cooled || IsQuiet(DateTime.Now) || CliTools.FindCodex() == null) return;
            }
            if (view == View.Panel) RebuildCards();
            bool ok = await CodexPoller.PingAsync();
            codexFailStreak = ok ? 0 : codexFailStreak + 1;
            codex = await Task.Run(() => LimitsReader.ReadCodex());
            History.Add("codex", codex);
            UpdateCharacter();
            if (view != View.Menu) RebuildCards();
            CheckAlerts();
        }

        /// <summary>
        /// Claude 資料太舊時，在背景叫 Claude Code 回答一次來取得最新額度。
        /// force = true 是使用者按了「立即更新」。
        /// </summary>
        async void MaybePingClaude(bool force)
        {
            if (ClaudePoller.Running) return;
            if (!force)
            {
                int m = settings.ClaudeAutoMinutes;
                if (m <= 0) return;
                long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
                bool stale = claude == null || now - claude.CapturedAt >= m * 60;
                // 失敗第一次：5 分鐘後重試；連續失敗：照平常的間隔
                double wait = failStreak == 1 ? 5 : m;
                bool cooled = (DateTime.Now - ClaudePoller.LastAttempt).TotalMinutes >= wait;
                if (!stale || !cooled || IsQuiet(DateTime.Now) || ClaudePoller.FindClaude() == null) return;
            }
            if (view == View.Panel) RebuildCards();
            bool ok = await ClaudePoller.PingAsync();
            failStreak = ok ? 0 : failStreak + 1;
            claude = await Task.Run(() => LimitsReader.ReadClaude());
            History.Add("claude", claude);
            UpdateCharacter();
            if (view != View.Menu) RebuildCards();
            CheckAlerts();
        }

        IEnumerable<double> AllRemaining()
        {
            foreach (var w in new[] { claude?.FiveHour, claude?.Week, codex?.FiveHour, codex?.Week,
                                      ag?.Gemini?.FiveHour, ag?.Gemini?.Week, ag?.Claude?.FiveHour, ag?.Claude?.Week,
                                      ag?.Argon?.FiveHour, ag?.Argon?.Week })
                if (w != null) yield return w.Remaining;
        }

        void UpdateCharacter()
        {
            var rems = AllRemaining().ToList();
            Mood mood;
            string status;
            Brush antenna;
            double? lowest = null;
            if (rems.Count == 0)
            {
                mood = Mood.Waiting; status = "等待資料"; antenna = Ui.B("#8A94A6");
            }
            else
            {
                double low = rems.Min();
                lowest = low;
                antenna = Ui.ColorFor(low);
                if (low > 50) { mood = Mood.Happy; status = "額度充足"; }
                else if (low > 10) { mood = Mood.Tired; status = "最低剩 " + Math.Round(low) + "%"; }
                else { mood = Mood.Sleep; status = "快用完了…"; }
            }
            statusText.Text = status;
            string level = Sprites.LevelFor(lowest);
            bool useSprite = !Skins.Available && Sprites.Available;
            var key = (useSprite ? level : antenna.ToString() + "|" + (lowest.HasValue ? Math.Round(lowest.Value).ToString() : "-"))
                      + "|" + settings.Size + "|" + Skins.Signature();
            if (lastMood != mood || lastAntenna != key)
            {
                FrameworkElement chr;
                if (Skins.Available) chr = new SkinView(mood);
                else if (useSprite) chr = new SpriteView(mood, level);
                else chr = new CharacterView(mood, antenna, lowest, false);
                var (w, h) = SizeDims[Math.Clamp(settings.Size, 0, 2)];
                chr.Width = w;
                chr.Height = h;
                charHost.Content = chr;
                if (charBox != null) charBox.Width = Math.Max(136, w + 12);
                lastMood = mood;
                lastAntenna = key;
            }
            if (tray != null && trayLevel != level)
            {
                var ic = Sprites.TrayIcon(level);
                if (ic != null) { var old = tray.Icon; tray.Icon = ic; trayLevel = level; if (old != null && old != ic) old.Dispose(); }
            }
            if (tray != null)
            {
                var text = "額度小幫手 — " + status;
                tray.Text = text.Length > 60 ? text.Substring(0, 60) : text;
            }
        }

        /// <summary>點小額時說的話：目前的額度摘要。</summary>
        string SummaryText()
        {
            string Part(string name, ProviderLimits p) =>
                p == null ? name + "：還沒有資料"
                          : name + "：5h " + Pct(p.FiveHour) + "、Week " + Pct(p.Week);
            string Pct(LimitWindow w) => w == null ? "--" : Math.Round(w.Remaining) + "%";
            if (claude == null && codex == null && ag == null) return "我還在等額度資料喔～";
            var text = Part("Claude", claude) + "\n" + Part("ChatGPT/Codex", codex);
            if (ag != null)
            {
                text += "\n" + Part("AGV Gemini", ag.Gemini) + "\n" + Part("AGV Claude/GPT", ag.Claude);
                if (ag.Argon != null) text += "\nAGV Argon：Week " + Pct(ag.Argon.Week);
            }
            return text;
        }

        readonly Dictionary<string, double> lastRemaining = new Dictionary<string, double>();

        void CheckAlerts()
        {
            void Check(string key, LimitWindow w)
            {
                if (w == null) return;
                double r = w.Remaining;

                // 額度重置：之前用掉不少（剩不到 70%），現在回到 99% 以上
                if (lastRemaining.TryGetValue(key, out double prev) && prev < 70 && r >= 99)
                {
                    Say(key + "重置了！可以盡情用囉～", 5000);
                    (charHost.Content as ICharacter)?.Jump();
                    (charHost.Content as ICharacter)?.Act("happy", 2.5);
                    if (settings.Notify && tray != null)
                        tray.ShowBalloonTip(5000, "額度重置", key + "已經重置，又是滿滿的了！", WF.ToolTipIcon.Info);
                }
                lastRemaining[key] = r;

                // 10 分鐘內掉 5% 以上：小額跑起來（接下來 3 分鐘）
                var nowT = DateTime.Now;
                if (!dropAnchor.TryGetValue(key, out var an) || nowT - an.t > TimeSpan.FromMinutes(10) || r > an.v)
                    dropAnchor[key] = (nowT, r);
                else if (an.v - r >= 5)
                {
                    if (nowT >= runUntil) Say("額度掉好快！我要跑起來了～", 3500);
                    runUntil = nowT.AddMinutes(3);
                    dropAnchor[key] = (nowT, r);
                }

                alerted.TryGetValue(key, out bool was);
                if (r < 20 && !was && !w.IsReset)
                {
                    alerted[key] = true;
                    if (settings.Notify && tray != null)
                        tray.ShowBalloonTip(5000, "額度提醒", key + "剩 " + Math.Round(r) + "%，" + Ui.ResetText(w), WF.ToolTipIcon.Warning);
                }
                else if (r >= 30) alerted[key] = false;
            }
            Check("Claude 5 小時額度", claude?.FiveHour);
            Check("Claude Week", claude?.Week);
            Check("ChatGPT/Codex 5 小時額度", codex?.FiveHour);
            Check("ChatGPT/Codex Week", codex?.Week);
            Check("AGV Gemini 5 小時額度", ag?.Gemini?.FiveHour);
            Check("AGV Gemini Week", ag?.Gemini?.Week);
            Check("AGV Claude/GPT 5 小時額度", ag?.Claude?.FiveHour);
            Check("AGV Claude/GPT Week", ag?.Claude?.Week);
            Check("AGV Argon 5 小時額度", ag?.Argon?.FiveHour);
            Check("AGV Argon Week", ag?.Argon?.Week);

            // 預測 30 分鐘內會用完：提醒一次（每個重置週期最多一次）
            void Predict(string key, string prov, ProviderLimits p)
            {
                if (p?.FiveHour == null) return;
                var pr = History.Predict(prov, p.FiveHour, true, p.CapturedAt);
                string k = key + p.FiveHour.ResetsAt;
                if (pr == null || !pr.RunsOut || pr.Eta.TotalMinutes > 30 || !predAlerted.Add(k)) return;
                Say(key + "：" + pr.Text + "，省著點用喔！", 6000);
                if (settings.Notify && tray != null)
                    tray.ShowBalloonTip(5000, "額度預測", key + "：" + pr.Text, WF.ToolTipIcon.Warning);
            }
            Predict("Claude 5 小時額度", "claude", claude);
            Predict("ChatGPT/Codex 5 小時額度", "codex", codex);
            Predict("AGV Gemini 5 小時額度", "ag-gemini", ag?.Gemini);
            Predict("AGV Claude/GPT 5 小時額度", "ag-claude", ag?.Claude);
        }

        // ---------------- 系統匣圖示 ----------------

        void BuildTray()
        {
            tray = new WF.NotifyIcon { Icon = Sprites.TrayIcon("none") ?? MakeTrayIcon(), Text = "額度小幫手", Visible = true };
            var menu = new WF.ContextMenuStrip();
            menu.Items.Add("顯示 / 隱藏小人物", null, (s, e) => ToggleVisible());
            menu.Items.Add("叫小額回主螢幕", null, (s, e) => RecallToPrimary());
            menu.Items.Add("額度總覽", null, (s, e) => { if (!IsVisible) Show(); Activate(); ShowPanel("all"); });
            menu.Items.Add("詳細用量", null, (s, e) => OpenDetails());
            var sizeMenu = new WF.ToolStripMenuItem("人物大小");
            for (int i = 0; i < 3; i++)
            {
                int n = i;
                var it = new WF.ToolStripMenuItem(SizeNames[i]) { Checked = settings.Size == i };
                it.Click += (s, e) => SetSize(n);
                sizeMenu.DropDownItems.Add(it);
            }
            sizeMenu.DropDownOpening += (s, e) => { for (int i = 0; i < 3; i++) ((WF.ToolStripMenuItem)sizeMenu.DropDownItems[i]).Checked = settings.Size == i; };
            menu.Items.Add(sizeMenu);
            var updItem = new WF.ToolStripMenuItem("檢查新版本");
            updItem.Click += async (s, e) =>
            {
                if (UpdateChecker.HasNewer) { OpenUpdatePage(); return; }
                bool newer = await UpdateChecker.CheckAsync();
                if (newer) OpenUpdatePage();
                else tray.ShowBalloonTip(4000, "額度小幫手", UpdateChecker.LatestTag == null
                    ? "現在連不上 GitHub，稍後再試試。"
                    : "已經是最新版（v" + UpdateChecker.Current.ToString(3) + "）", WF.ToolTipIcon.Info);
            };
            menu.Opening += (s, e) => updItem.Text = UpdateChecker.HasNewer ? "🎉 下載新版本 " + UpdateChecker.LatestTag : "檢查新版本";
            menu.Items.Add(updItem);
            menu.Items.Add(new WF.ToolStripSeparator());
            menu.Items.Add("結束", null, (s, e) => ExitApp());
            tray.ContextMenuStrip = menu;
            tray.MouseDoubleClick += (s, e) => ToggleVisible();
        }

        void SetSize(int n)
        {
            settings.Size = Math.Clamp(n, 0, 2);
            settings.Save();
            UpdateCharacter();
            RebuildCards();
            Say("這個大小可以嗎？", 2500);
        }

        void ToggleVisible()
        {
            fsHidden = false;   // 使用者自己決定顯示或隱藏，全螢幕偵測就不插手這一次
            if (IsVisible) Hide(); else { Show(); Activate(); }
        }

        /// <summary>系統匣「叫小額回主螢幕」：跑到別的螢幕或找不到時，回到主螢幕右下角。</summary>
        void RecallToPrimary()
        {
            fsHidden = false;
            if (!IsVisible) Show();
            var wa = SystemParameters.WorkArea;
            Left = wa.Right - Width - 24;
            Top = wa.Bottom - Height;
            settings.Left = Left;
            settings.Top = Top;
            settings.Save();
            Activate();
            Say("我回來囉～", 2500);
        }

        /// <summary>全螢幕（遊戲、影片、簡報）在小額同一個螢幕上時暫時躲起來，結束後再出現。</summary>
        void FullscreenStep()
        {
            if (!settings.HideFullscreen)
            {
                if (fsHidden) { fsHidden = false; Show(); }
                return;
            }
            if (mouseDown) return;
            bool fs = Fullscreen.IsActiveOnSameMonitor(new WindowInteropHelper(this).Handle);
            if (fs && IsVisible && !fsHidden)
            {
                fsHidden = true;
                SetView(View.None);
                Hide();
            }
            else if (!fs && fsHidden)
            {
                fsHidden = false;
                Show();
            }
        }

        /// <summary>檢查 GitHub 上有沒有新版本；同一個新版本只主動提醒一次。</summary>
        async Task CheckUpdateAsync()
        {
            if (!settings.UpdateCheck) return;
            if (!await UpdateChecker.CheckAsync()) return;
            if (view == View.Menu) RebuildCards();
            if (settings.UpdateNotified == UpdateChecker.LatestTag) return;
            settings.UpdateNotified = UpdateChecker.LatestTag;
            settings.Save();
            Say("有新版本 " + UpdateChecker.LatestTag + " 囉！點我打開選單就能下載～", 7000);
            try { tray?.ShowBalloonTip(6000, "額度小幫手有新版本", UpdateChecker.LatestTag + " 已經發佈，到選單或系統匣圖示就能下載。", WF.ToolTipIcon.Info); } catch { }
        }

        void OpenUpdatePage()
        {
            try { Process.Start(new ProcessStartInfo(UpdateChecker.LatestUrl ?? ("https://github.com/" + UpdateChecker.Repo + "/releases/latest")) { UseShellExecute = true }); }
            catch (Exception ex) { ErrorLog.Write("打開下載頁", ex); }
        }

        static SD.Icon MakeTrayIcon()
        {
            var bmp = new SD.Bitmap(32, 32);
            using (var g = SD.Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SD.Drawing2D.SmoothingMode.AntiAlias;
                g.Clear(SD.Color.Transparent);
                using var body = new SD.SolidBrush(SD.Color.FromArgb(232, 238, 246));
                using var face = new SD.SolidBrush(SD.Color.FromArgb(20, 24, 32));
                using var eye = new SD.SolidBrush(SD.Color.FromArgb(127, 240, 192));
                g.FillEllipse(body, 3, 4, 26, 26);
                g.FillRectangle(face, 8, 11, 16, 11);
                g.FillEllipse(eye, 10, 14, 4, 4);
                g.FillEllipse(eye, 18, 14, 4, 4);
            }
            return SD.Icon.FromHandle(bmp.GetHicon());
        }

        // ---------------- 不出現在 Alt+Tab ----------------

        [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr hWnd, int nIndex);
        [DllImport("user32.dll")] static extern int SetWindowLong(IntPtr hWnd, int nIndex, int dwNewLong);
        const int GWL_EXSTYLE = -20, WS_EX_TOOLWINDOW = 0x80;

        void MakeToolWindow()
        {
            try
            {
                var h = new WindowInteropHelper(this).Handle;
                SetWindowLong(h, GWL_EXSTYLE, GetWindowLong(h, GWL_EXSTYLE) | WS_EX_TOOLWINDOW);
            }
            catch { }
        }
    }
}
