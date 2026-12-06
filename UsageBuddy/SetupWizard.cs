using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace UsageBuddy
{
    /// <summary>
    /// 設定導覽：第一次開啟時自動出現，也可以從 設定 →「設定導覽」打開。
    /// 一項一項檢查需要的東西，沒好的直接給按鈕處理。
    /// </summary>
    public class SetupWizard : Window
    {
        readonly AppSettings settings;
        readonly Action pingClaude;
        readonly StackPanel list = new StackPanel();

        public SetupWizard(AppSettings settings, Action pingClaude)
        {
            this.settings = settings;
            this.pingClaude = pingClaude;
            Title = "額度小幫手 — 設定導覽";
            Width = 520;
            SizeToContent = SizeToContent.Height;
            ResizeMode = ResizeMode.NoResize;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            Background = Ui.B("#1B2230");
            FontFamily = Ui.Font;
            // 不設「永遠在最上層」，避免按「設定」時跳出的確認視窗被擋在後面
            Loaded += (s, e) => Activate();
            Activated += (s, e) => { if (IsLoaded) Rebuild(); };   // 從安裝視窗切回來時重新檢查

            var root = new StackPanel { Margin = new Thickness(26, 22, 26, 22) };
            root.Children.Add(Ui.T("嗨！我是小額", 20, Ui.Text, FontWeights.Bold));
            var intro = Ui.T("我會幫你盯著 Claude、Codex 和 Antigravity 的額度。先確認幾件事，有打勾的就代表準備好了。", 13, Ui.Sub);
            intro.Margin = new Thickness(0, 6, 0, 16);
            root.Children.Add(intro);
            root.Children.Add(list);

            var done = Btn("完成", true);
            done.HorizontalAlignment = HorizontalAlignment.Right;
            done.Margin = new Thickness(0, 18, 0, 0);
            done.MouseLeftButtonUp += (s, e) => Close();
            root.Children.Add(done);
            Content = root;

            Closed += (s, e) => { settings.FirstRunDone = true; settings.Save(); };
            Rebuild();
        }

        void Rebuild()
        {
            list.Children.Clear();

            // 0. 一鍵安裝 CLI 工具
            var missing = CliTools.Missing();
            list.Children.Add(Item(missing.Length == 0, "CLI 工具（Claude Code、Codex CLI、Antigravity CLI）",
                missing.Length == 0
                    ? "三個都裝好了。小額會透過它們讀取最新額度。"
                    : "還沒安裝：" + string.Join("、", missing) + "。\n按「一鍵安裝」會打開安裝視窗，全部使用官方指令，裝好後各自用瀏覽器登入一次即可。",
                missing.Length == 0 ? null : "一鍵安裝",
                () =>
                {
                    if (!CliTools.LaunchInstaller())
                        MessageBox.Show(this, "沒辦法打開安裝視窗，詳細原因記在 error.log。", "額度小幫手");
                }));

            // 1. Codex
            bool codex = Directory.Exists(Path.Combine(AppPaths.CodexHome, "sessions"));
            list.Children.Add(Item(codex, "ChatGPT/Codex",
                codex ? "找到 Codex 的紀錄，會自動讀取額度，不用設定。"
                      : "還沒找到 Codex 的紀錄。用 Codex（CLI、VS Code 擴充套件或 Codex App）送出一則訊息後就會出現。",
                null, null));

            // 1b. Antigravity（選用）：透過 agy 狀態列讀取
            bool agApp = Directory.Exists(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "antigravity"));
            bool agy = CliTools.FindAgy() != null;
            if (agApp || agy)
            {
                bool agyLine = AgySetup.IsConfigured();
                list.Children.Add(Item(agy && agyLine, "AGV（Antigravity：Gemini、Claude/GPT、Argon）",
                    !agy ? "需要 Antigravity CLI（agy）才能讀取額度。請用上面的「一鍵安裝」裝好後，在 PowerShell 輸入 agy 登入 Google 帳號。"
                    : agyLine ? "已設定 agy 狀態列。你用 agy 時，額度會即時更新。"
                    : "按「設定」讓 agy 把額度交給小額（agy 原本的狀態列會保留）。",
                    agy && !agyLine ? "設定" : null, () => { AgySetup.Run(); Rebuild(); }));
            }

            // 2. Claude Code
            bool claude = ClaudePoller.FindClaude() != null;
            list.Children.Add(Item(claude, "Claude Code（終端機版）",
                claude ? "已安裝。" :
                "要看 Claude 額度需要它。用上面的「一鍵安裝」裝好後，在 PowerShell 輸入 claude 登入。",
                null, null));

            // 3. 狀態列
            bool line = ClaudeSetup.IsConfigured();
            list.Children.Add(Item(line, "Claude Code 狀態列",
                line ? "已設定。你用 Claude Code 時，額度會即時更新。" : "設定後，你用 Claude Code 時額度會即時更新（建議）。",
                line ? null : "設定", () => { ClaudeSetup.Run(); Rebuild(); }));

            // 4. 自動更新
            bool auto = settings.ClaudeAutoMinutes > 0;
            list.Children.Add(Item(auto, "Claude 每 30 分鐘自動更新",
                auto ? "已開啟。就算你只用 Claude App 或網頁，額度也會定時更新（每次用掉一點點額度）。"
                     : "已關閉。只會在你用 Claude Code，或按面板上的 ↻ 時更新。",
                claude ? "立即更新一次" : null, () => pingClaude?.Invoke()));

            // 5. 開機啟動
            bool start = AutoStart.IsOn();
            list.Children.Add(Item(start, "開機自動啟動",
                start ? "已開啟。" : "建議開啟，開機後小額就會自動出現。",
                start ? null : "開啟", () => { AutoStart.Set(true); Rebuild(); }));
        }

        UIElement Item(bool ok, string title, string desc, string button, Action onClick)
        {
            var g = new Grid { Margin = new Thickness(0, 0, 0, 12) };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(30) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var mark = Ui.T(ok ? "✓" : "○", 18, ok ? Ui.Green : Ui.Dim, FontWeights.Bold);
            mark.VerticalAlignment = VerticalAlignment.Top;
            g.Children.Add(mark);

            var sp = new StackPanel();
            sp.Children.Add(Ui.T(title, 14, Ui.Text, FontWeights.SemiBold));
            var d = Ui.T(desc, 12, Ui.Sub);
            d.Margin = new Thickness(0, 3, 10, 0);
            sp.Children.Add(d);
            Grid.SetColumn(sp, 1);
            g.Children.Add(sp);

            if (button != null)
            {
                var b = Btn(button, false);
                b.VerticalAlignment = VerticalAlignment.Top;
                b.MouseLeftButtonUp += (s, e) => onClick?.Invoke();
                Grid.SetColumn(b, 2);
                g.Children.Add(b);
            }
            return g;
        }

        static Border Btn(string text, bool primary)
        {
            var b = new Border
            {
                Child = Ui.T(text, 13, primary ? Brushes.White : Ui.Text, FontWeights.SemiBold),
                Background = primary ? Ui.B("#3F7FE0") : Ui.B("#2E3646"),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(16, 7, 16, 8),
                Cursor = Cursors.Hand
            };
            var normal = b.Background;
            b.MouseEnter += (s, e) => b.Opacity = .85;
            b.MouseLeave += (s, e) => b.Opacity = 1;
            return b;
        }
    }
}
