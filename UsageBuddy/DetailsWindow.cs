using System;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace UsageBuddy
{
    /// <summary>詳細用量：最近 14 天每日 token（App 內視窗，不開瀏覽器）。</summary>
    public class DetailsWindow : Window
    {
        readonly StackPanel body = new StackPanel();

        public DetailsWindow()
        {
            Title = "額度小幫手 — 詳細用量";
            Width = 560;
            Height = 620;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            Background = Ui.B("#1B2230");
            FontFamily = Ui.Font;
            Topmost = true;

            var root = new DockPanel { Margin = new Thickness(24, 20, 24, 20) };
            var head = new StackPanel { Margin = new Thickness(0, 0, 0, 14) };
            head.Children.Add(Ui.T("每日 token 用量（最近 14 天）", 18, Ui.Text, FontWeights.Bold));
            var legend = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 8, 0, 0) };
            legend.Children.Add(Ui.Dot(Ui.ClaudeDot));
            legend.Children.Add(Ui.T("Claude Code", 12, Ui.Sub));
            legend.Children.Add(new Border { Width = 18 });
            legend.Children.Add(Ui.Dot(Ui.CodexDot));
            legend.Children.Add(Ui.T("Codex", 12, Ui.Sub));
            head.Children.Add(legend);
            head.Children.Add(Ui.T("只統計本機 CLI 的紀錄；網頁版的使用不包含在內。", 11, Ui.Dim));
            DockPanel.SetDock(head, Dock.Top);
            root.Children.Add(head);

            body.Children.Add(Ui.T("讀取中…", 13, Ui.Sub));
            root.Children.Add(new ScrollViewer { Content = body, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
            Content = root;

            Loaded += async (s, e) => await LoadAsync();
        }

        async Task LoadAsync()
        {
            var days = await Task.Run(() => UsageStats.Load(14));
            body.Children.Clear();

            long sumC = days.Sum(d => d.Claude), sumX = days.Sum(d => d.Codex);
            var tiles = new UniformGrid2(2);
            tiles.Add(Tile("Claude 14 天合計", UsageStats.Fmt(sumC), Ui.ClaudeDot));
            tiles.Add(Tile("Codex 14 天合計", UsageStats.Fmt(sumX), Ui.CodexDot));
            body.Children.Add(tiles.Grid);

            long max = Math.Max(1, days.Max(d => Math.Max(d.Claude, d.Codex)));
            foreach (var d in days.AsEnumerable().Reverse())
            {
                var row = new Grid { Margin = new Thickness(0, 6, 0, 6) };
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(70) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

                var date = Ui.T(d.Date.ToString("MM/dd ddd", new System.Globalization.CultureInfo("zh-TW")), 12,
                    d.Date == DateTime.Today ? Ui.Text : Ui.Sub);
                row.Children.Add(date);

                var bars = new StackPanel();
                bars.Children.Add(BarLine(d.Claude, max, Ui.ClaudeDot));
                bars.Children.Add(BarLine(d.Codex, max, Ui.CodexDot));
                Grid.SetColumn(bars, 1);
                row.Children.Add(bars);
                body.Children.Add(row);
            }
        }

        static UIElement Tile(string label, string value, Brush dot)
        {
            var b = new Border { Background = Ui.Card, CornerRadius = new CornerRadius(10), Padding = new Thickness(14, 10, 14, 12), Margin = new Thickness(0, 0, 8, 12) };
            var sp = new StackPanel();
            var top = new StackPanel { Orientation = Orientation.Horizontal };
            top.Children.Add(Ui.Dot(dot, 8));
            top.Children.Add(Ui.T(label, 12, Ui.Sub));
            sp.Children.Add(top);
            sp.Children.Add(Ui.T(value, 22, Ui.Text, FontWeights.Bold));
            b.Child = sp;
            return b;
        }

        static UIElement BarLine(long value, long max, Brush color)
        {
            var g = new Grid { Height = 16, Margin = new Thickness(0, 1, 0, 1) };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(64) });

            double frac = value / (double)max;
            var track = new Grid();
            track.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Max(frac, 0.0001), GridUnitType.Star) });
            track.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Max(1 - frac, 0.0001), GridUnitType.Star) });
            if (value > 0) track.Children.Add(new Border { Background = color, CornerRadius = new CornerRadius(3), Height = 10 });
            g.Children.Add(track);

            var t = Ui.T(value > 0 ? UsageStats.Fmt(value) : "—", 11, Ui.Sub);
            t.HorizontalAlignment = HorizontalAlignment.Right;
            Grid.SetColumn(t, 1);
            g.Children.Add(t);
            return g;
        }

        /// <summary>簡單的 N 欄格子。</summary>
        class UniformGrid2
        {
            public readonly Grid Grid = new Grid();
            int count;
            readonly int cols;
            public UniformGrid2(int cols)
            {
                this.cols = cols;
                for (int i = 0; i < cols; i++) Grid.ColumnDefinitions.Add(new ColumnDefinition());
            }
            public void Add(UIElement e)
            {
                if (count % cols == 0) Grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                Grid.SetColumn(e, count % cols);
                Grid.SetRow(e, count / cols);
                Grid.Children.Add(e);
                count++;
            }
        }
    }
}
