using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using SD = System.Drawing;

namespace UsageBuddy
{
    /// <summary>內建圖格（方向 A：額度電池）。圖片放在程式裡的 sprites.*.png。</summary>
    public static class Sprites
    {
        static readonly Dictionary<string, BitmapSource> cache = new Dictionary<string, BitmapSource>();
        static readonly Assembly asm = typeof(Sprites).Assembly;

        /// <summary>依最低剩餘額度決定電池格數：full / mid / low / none。</summary>
        public static string LevelFor(double? lowest) =>
            lowest == null ? "none" : lowest > 50 ? "full" : lowest > 20 ? "mid" : "low";

        public static bool Available => asm.GetManifestResourceInfo("sprites.idle_0_full.png") != null;

        public static BitmapSource Get(string state, int i, string level)
        {
            string key = state + "_" + i + "_" + level;
            if (cache.TryGetValue(key, out var b)) return b;
            BitmapSource bmp = null;
            try
            {
                using var s = asm.GetManifestResourceStream("sprites." + key + ".png");
                if (s != null)
                {
                    var bi = new BitmapImage();
                    bi.BeginInit();
                    bi.CacheOption = BitmapCacheOption.OnLoad;
                    bi.StreamSource = s;
                    bi.EndInit();
                    bi.Freeze();
                    bmp = bi;
                }
            }
            catch (Exception ex) { ErrorLog.Write("讀取內建圖格 " + key, ex); }
            cache[key] = bmp;
            return bmp;
        }

        static readonly Dictionary<string, int> counts = new Dictionary<string, int>();

        public static int Count(string state)
        {
            if (counts.TryGetValue(state, out var c)) return c;
            int n = 0;
            while (asm.GetManifestResourceInfo("sprites." + state + "_" + n + "_full.png") != null) n++;
            counts[state] = n;
            return n;
        }

        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr h);
        static IntPtr lastIcon = IntPtr.Zero;

        /// <summary>系統匣圖示：小額的頭，電池髮夾就是額度燈。</summary>
        public static SD.Icon TrayIcon(string level)
        {
            try
            {
                using var s = asm.GetManifestResourceStream("tray." + level + ".png");
                if (s == null) return null;
                using var src = new SD.Bitmap(s);
                using var bmp = new SD.Bitmap(32, 32);
                using (var g = SD.Graphics.FromImage(bmp))
                {
                    g.InterpolationMode = SD.Drawing2D.InterpolationMode.HighQualityBicubic;
                    g.Clear(SD.Color.Transparent);
                    g.DrawImage(src, 0, 0, 32, 32);
                }
                var h = bmp.GetHicon();
                var icon = (SD.Icon)SD.Icon.FromHandle(h).Clone();
                DestroyIcon(h);
                return icon;
            }
            catch (Exception ex) { ErrorLog.Write("系統匣圖示", ex); return null; }
        }
    }

    /// <summary>用內建圖格畫的小額，會依狀態播放不同動作。</summary>
    public class SpriteView : Viewbox, ICharacter
    {
        readonly Image img = new Image { Stretch = Stretch.Uniform };
        readonly TranslateTransform hop = new TranslateTransform();
        readonly ScaleTransform flip = new ScaleTransform(1, 1);
        readonly DispatcherTimer tick = new DispatcherTimer();
        readonly DispatcherTimer blinkTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
        readonly Random rnd = new Random();
        readonly Mood mood;
        readonly string level;
        bool batteryOff;           // 快沒電時最後一格閃爍

        string baseState;          // 平常的狀態
        string state;              // 現在播放的狀態
        int frame;
        bool walking, running, resting;
        DateTime actUntil = DateTime.MinValue;
        DateTime nextBlink;

        public SpriteView(Mood mood, string level)
        {
            this.mood = mood;
            this.level = level;
            Stretch = Stretch.Uniform;
            var tg = new TransformGroup();
            tg.Children.Add(flip);
            tg.Children.Add(hop);
            img.RenderTransformOrigin = new Point(.5, .5);
            img.RenderTransform = tg;
            var holder = new Grid { Width = 300, Height = 360 };
            holder.Children.Add(img);
            Child = holder;

            baseState = mood switch
            {
                Mood.Happy => "idle",
                Mood.Tired => "pant",
                Mood.Sleep => "yawn",      // 先打哈欠，播完就睡著
                _ => "worried"
            };
            nextBlink = DateTime.Now.AddSeconds(2 + rnd.NextDouble() * 3);
            Switch(baseState);

            tick.Tick += (s, e) => Step();
            blinkTimer.Tick += (s, e) =>
            {
                batteryOff = !batteryOff;
                Show();
            };
            Loaded += (s, e) => { tick.Start(); if (level == "low") blinkTimer.Start(); };
            Unloaded += (s, e) => { tick.Stop(); blinkTimer.Stop(); };
        }

        static int Ms(string st, int f) => st switch
        {
            "idle" => 800,
            "blink" => 140,
            "walk" => 150,
            "run" => 90,
            "pant" => 380,
            "sleep" => 950,
            "worried" => 600,
            "wave" => 260,
            "happy" => 200,
            "yawn" => new[] { 450, 500, 1000, 600 }[Math.Min(f, 3)],
            _ => 500
        };

        void Switch(string st)
        {
            state = st;
            frame = 0;
            tick.Interval = TimeSpan.FromMilliseconds(Ms(st, 0));
            Show();
        }

        void Show()
        {
            string lv = level == "low" && batteryOff ? "lowoff" : level;
            var b = Sprites.Get(state, frame, lv) ?? Sprites.Get(state, 0, lv);
            if (b != null) img.Source = b;
        }

        /// <summary>現在該播哪個狀態（優先順序：特別動作 > 休息 > 跑 > 走 > 平常）。</summary>
        string Wanted()
        {
            if (DateTime.Now < actUntil) return state;
            if (resting) return "rest";
            if (running) return "run";
            if (walking) return "walk";
            return baseState;
        }

        void Step()
        {
            var want = Wanted();
            if (want != state && !(state == "blink" && want == "idle"))
            {
                Switch(want);
                return;
            }
            int n = Sprites.Count(state);
            frame++;
            if (frame >= n)
            {
                if (state == "yawn") { baseState = "sleep"; Switch("sleep"); return; }
                if (state == "blink") { Switch("idle"); return; }
                frame = 0;
            }
            // 平常站著時偶爾眨眼
            if (state == "idle" && DateTime.Now >= nextBlink)
            {
                nextBlink = DateTime.Now.AddSeconds(2.5 + rnd.NextDouble() * 4);
                Switch("blink");
                return;
            }
            tick.Interval = TimeSpan.FromMilliseconds(Ms(state, frame));
            Show();
        }

        /// <summary>播一個特別動作（happy / wave / worried / yawn）幾秒。</summary>
        public void Act(string action, double seconds)
        {
            if (Sprites.Count(action) == 0) return;
            actUntil = DateTime.Now.AddSeconds(seconds);
            flip.ScaleX = 1;
            Switch(action);
        }

        public void SetRun(bool on) => running = on;

        public void SetWalking(bool on, int dir)
        {
            walking = on;
            if (!on) running = false;
            if (DateTime.Now >= actUntil) flip.ScaleX = on && dir < 0 ? -1 : 1;   // 圖面向右，往左走就翻過來
        }

        public void Rest(bool on) => resting = on;

        public void Jump()
        {
            Act("happy", .7);
            var k = new DoubleAnimationUsingKeyFrames { Duration = TimeSpan.FromSeconds(.5) };
            k.KeyFrames.Add(new EasingDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.Zero)));
            k.KeyFrames.Add(new EasingDoubleKeyFrame(-40, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(.22)), new QuadraticEase { EasingMode = EasingMode.EaseOut }));
            k.KeyFrames.Add(new EasingDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(.44)), new QuadraticEase { EasingMode = EasingMode.EaseIn }));
            k.KeyFrames.Add(new EasingDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(.5))));
            hop.BeginAnimation(TranslateTransform.YProperty, k);
        }
    }
}
