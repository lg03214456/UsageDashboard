using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Shapes;

namespace UsageBuddy
{
    /// <summary>共用的顏色和小元件（全部用程式碼畫，不用 XAML）。</summary>
    public static class Ui
    {
        public static readonly FontFamily Font = new FontFamily("Microsoft JhengHei UI, Segoe UI");

        public static SolidColorBrush B(string hex)
        {
            var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
            b.Freeze();
            return b;
        }

        public static readonly SolidColorBrush Card = B("#1E232D");
        public static readonly SolidColorBrush CardBorder = B("#363F50");
        public static readonly SolidColorBrush Hover = B("#2A2F3A");
        public static readonly SolidColorBrush Track = B("#2A3140");
        public static readonly SolidColorBrush Text = B("#E8ECF2");
        public static readonly SolidColorBrush Sub = B("#AAB4C4");
        public static readonly SolidColorBrush Dim = B("#8A94A6");
        public static readonly SolidColorBrush Green = B("#3FB27F");
        public static readonly SolidColorBrush Amber = B("#E0A030");
        public static readonly SolidColorBrush Red = B("#E05555");
        public static readonly SolidColorBrush ClaudeDot = B("#D97757");
        public static readonly SolidColorBrush CodexDot = B("#10A37F");
        public static readonly SolidColorBrush GeminiDot = B("#4C8DF6");
        public static readonly SolidColorBrush AgClaudeDot = B("#A78BFA");
        public static readonly SolidColorBrush ArgonDot = B("#F2994A");

        public static SolidColorBrush ColorFor(double remaining) =>
            remaining > 50 ? Green : remaining > 20 ? Amber : Red;

        public static Border CardBorderBox(double width)
        {
            return new Border
            {
                Width = width,
                Background = Card,
                BorderBrush = CardBorder,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(12),
                Padding = new Thickness(14, 12, 14, 14),
                Margin = new Thickness(0, 0, 0, 8),
                Effect = new DropShadowEffect { BlurRadius = 18, ShadowDepth = 4, Opacity = 0.45, Color = Colors.Black }
            };
        }

        public static TextBlock T(string text, double size = 13, Brush color = null, FontWeight? weight = null)
        {
            return new TextBlock
            {
                Text = text,
                FontSize = size,
                Foreground = color ?? Text,
                FontFamily = Font,
                FontWeight = weight ?? FontWeights.Normal,
                VerticalAlignment = VerticalAlignment.Center,
                TextWrapping = TextWrapping.Wrap
            };
        }

        public static Ellipse Dot(Brush b, double size = 9) =>
            new Ellipse { Width = size, Height = size, Fill = b, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) };

        /// <summary>一條額度條：標題、剩餘 %、進度條、重置時間。</summary>
        public static FrameworkElement Bar(string label, LimitWindow w, bool compact)
        {
            var sp = new StackPanel { Margin = new Thickness(0, compact ? 3 : 6, 0, compact ? 3 : 4) };
            var top = new DockPanel { LastChildFill = false };
            top.Children.Add(T(label, compact ? 11 : 12, Sub));

            double rem = w?.Remaining ?? 0;
            var right = new TextBlock { FontFamily = Font, VerticalAlignment = VerticalAlignment.Center };
            if (w == null)
            {
                right.Inlines.Add(new System.Windows.Documents.Run("—") { Foreground = Dim, FontSize = 12 });
            }
            else if (compact)
            {
                right.Inlines.Add(new System.Windows.Documents.Run(Math.Round(rem) + "%") { Foreground = Text, FontSize = 11, FontWeight = FontWeights.SemiBold });
            }
            else
            {
                right.Inlines.Add(new System.Windows.Documents.Run("剩餘 ") { Foreground = Sub, FontSize = 12 });
                right.Inlines.Add(new System.Windows.Documents.Run(Math.Round(rem) + "%") { Foreground = Text, FontSize = 18, FontWeight = FontWeights.Bold });
            }
            DockPanel.SetDock(right, Dock.Right);
            top.Children.Add(right);
            sp.Children.Add(top);

            double h = compact ? 6 : 10;
            var track = new Border { Height = h, CornerRadius = new CornerRadius(h / 2), Background = Track, Margin = new Thickness(0, 4, 0, 0), ClipToBounds = true };
            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Max(rem, 0.001), GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Max(100 - rem, 0.001), GridUnitType.Star) });
            var fill = new Border { CornerRadius = new CornerRadius(h / 2), Background = ColorFor(rem) };
            if (w != null && rem > 0) grid.Children.Add(fill);
            track.Child = grid;
            sp.Children.Add(track);

            if (!compact && w != null)
                sp.Children.Add(new TextBlock { Text = ResetText(w), FontSize = 11, Foreground = Dim, FontFamily = Font, Margin = new Thickness(0, 4, 0, 0) });
            return sp;
        }

        static readonly CultureInfo Tw = new CultureInfo("zh-TW");

        public static string ResetText(LimitWindow w)
        {
            if (w.ResetsAt == null) return "";
            if (w.IsReset) return "已重置（上次紀錄後已過重置時間）";
            var at = DateTimeOffset.FromUnixTimeSeconds(w.ResetsAt.Value).LocalDateTime;
            var left = at - DateTime.Now;
            return Duration(left) + "後重置（" + at.ToString(left.TotalHours >= 20 ? "ddd HH:mm" : "HH:mm", Tw) + "）";
        }

        public static string Duration(TimeSpan t)
        {
            if (t < TimeSpan.Zero) t = TimeSpan.Zero;
            if (t.TotalDays >= 1) return (int)t.TotalDays + " 天 " + t.Hours + " 小時";
            if (t.TotalHours >= 1) return (int)t.TotalHours + " 小時 " + t.Minutes + " 分";
            return Math.Max(1, t.Minutes) + " 分";
        }

        public static string Ago(long unix)
        {
            if (unix <= 0) return "";
            var m = (DateTimeOffset.UtcNow.ToUnixTimeSeconds() - unix) / 60.0;
            if (m < 1) return "剛剛";
            if (m < 60) return (int)m + " 分鐘前";
            if (m < 1440) return (int)(m / 60) + " 小時前";
            return (int)(m / 1440) + " 天前";
        }

        /// <summary>可點擊的一列（選單項目）。</summary>
        public static Border MenuRow(string text, Action onClick, UIElement icon = null, UIElement trailing = null, Brush fg = null)
        {
            var dp = new DockPanel { LastChildFill = true };
            var iconBox = new Grid { Width = 18, Margin = new Thickness(0, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center };
            if (icon != null) iconBox.Children.Add(icon);
            DockPanel.SetDock(iconBox, Dock.Left);
            dp.Children.Add(iconBox);
            if (trailing != null) { DockPanel.SetDock(trailing, Dock.Right); dp.Children.Add(trailing); }
            dp.Children.Add(T(text, 14, fg ?? Text));

            var row = new Border { Child = dp, Padding = new Thickness(12, 10, 12, 10), CornerRadius = new CornerRadius(8), Background = Brushes.Transparent, Cursor = Cursors.Hand };
            row.MouseEnter += (s, e) => row.Background = Hover;
            row.MouseLeave += (s, e) => row.Background = Brushes.Transparent;
            row.MouseLeftButtonUp += (s, e) => { e.Handled = true; onClick?.Invoke(); };
            return row;
        }

        /// <summary>開關圖示。</summary>
        public static FrameworkElement Toggle(bool on)
        {
            var g = new Grid { Width = 34, Height = 20, VerticalAlignment = VerticalAlignment.Center };
            g.Children.Add(new Border { CornerRadius = new CornerRadius(10), Background = on ? Green : B("#4A5263") });
            g.Children.Add(new Ellipse
            {
                Width = 16, Height = 16, Fill = Brushes.White,
                HorizontalAlignment = on ? HorizontalAlignment.Right : HorizontalAlignment.Left,
                Margin = new Thickness(2, 0, 2, 0)
            });
            return g;
        }

        public static Path Icon(string data, Brush stroke = null)
        {
            return new Path
            {
                Data = Geometry.Parse(data),
                Stroke = stroke ?? Text,
                StrokeThickness = 2,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
                StrokeLineJoin = PenLineJoin.Round,
                Width = 16, Height = 16, Stretch = Stretch.Uniform
            };
        }

        public static Border Divider() => new Border { Height = 1, Background = B("#333B4A"), Margin = new Thickness(6, 4, 6, 4) };
    }
}
