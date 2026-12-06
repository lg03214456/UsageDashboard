using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace UsageBuddy
{
    /// <summary>小人物共通的動作（內建的小額和自訂圖片都支援）。</summary>
    public interface ICharacter
    {
        void Jump();
        void SetWalking(bool on, int dir);
        void Rest(bool on);
        /// <summary>播一個特別動作幾秒（內建小額才有：happy / wave / worried / yawn）。</summary>
        void Act(string action, double seconds) { }
        /// <summary>額度掉很快時改成跑步。</summary>
        void SetRun(bool on) { }
    }

    /// <summary>
    /// 自訂角色圖片：放在 %APPDATA%\UsageBuddy\skins\ 的 PNG。
    /// 檔名規則：&lt;狀態&gt;_&lt;編號&gt;.png，例如 happy_0.png、happy_1.png、walk_0.png。
    /// </summary>
    public static class Skins
    {
        public static readonly string[] States = { "happy", "tired", "sleep", "waiting", "walk" };

        public static string Folder => Path.Combine(AppPaths.DataDir, "skins");

        /// <summary>建立資料夾和說明檔，回傳資料夾路徑。</summary>
        public static string EnsureFolder()
        {
            Directory.CreateDirectory(Folder);
            var readme = Path.Combine(Folder, "說明.txt");
            if (!File.Exists(readme))
                File.WriteAllText(readme,
@"把你自己的角色圖片放在這個資料夾（透明背景 PNG，角色面向右邊），額度小幫手就會換成你的角色。

檔名規則：<狀態>_<編號>.png
  happy_0.png ...    額度充足（必備，至少要有 happy_0.png）
  tired_0.png ...    額度偏低
  sleep_0.png ...    額度快用完
  waiting_0.png ...  還沒有額度資料
  walk_0.png ...     走路（往左走時會自動左右翻轉）

每個狀態可以放任意張數，會依編號順序播放（大約每秒 6 張）。
缺少的狀態會用 happy 代替。
放好後大約 15 秒內就會換上；想換回小額，把這些 PNG 移走即可。
請使用你自己畫的、或有權使用的原創角色圖片。
", new UTF8Encoding(true));
            return Folder;
        }

        static List<string> FramesOf(string state)
        {
            try
            {
                if (!Directory.Exists(Folder)) return new List<string>();
                return Directory.GetFiles(Folder, state + "_*.png")
                    .Select(f => (f, n: int.TryParse(Path.GetFileNameWithoutExtension(f).Substring(state.Length + 1), out var i) ? i : int.MaxValue))
                    .Where(x => x.n != int.MaxValue)
                    .OrderBy(x => x.n)
                    .Select(x => x.f)
                    .ToList();
            }
            catch { return new List<string>(); }
        }

        /// <summary>有沒有可用的自訂角色（至少要有 happy_0.png）。</summary>
        public static bool Available => FramesOf("happy").Count > 0;

        /// <summary>資料夾內容的「指紋」，圖片有變就會不同，用來決定要不要重畫。</summary>
        public static string Signature()
        {
            try
            {
                if (!Directory.Exists(Folder)) return "none";
                var files = Directory.GetFiles(Folder, "*.png");
                return files.Length + ":" + (files.Length == 0 ? 0 : files.Max(f => File.GetLastWriteTimeUtc(f).Ticks));
            }
            catch { return "none"; }
        }

        public static List<BitmapSource> Load(string state)
        {
            var list = new List<BitmapSource>();
            var files = FramesOf(state);
            if (files.Count == 0 && state != "walk") files = FramesOf("happy");
            foreach (var f in files)
            {
                try
                {
                    var bmp = new BitmapImage();
                    bmp.BeginInit();
                    bmp.CacheOption = BitmapCacheOption.OnLoad;
                    bmp.UriSource = new Uri(f);
                    bmp.EndInit();
                    bmp.Freeze();
                    list.Add(bmp);
                }
                catch (Exception ex) { ErrorLog.Write("讀取角色圖片 " + Path.GetFileName(f), ex); }
            }
            return list;
        }
    }

    /// <summary>用自訂圖片畫的小人物。</summary>
    public class SkinView : Viewbox, ICharacter
    {
        readonly Image img = new Image { Stretch = Stretch.Uniform };
        readonly TranslateTransform jump = new TranslateTransform();
        readonly ScaleTransform flip = new ScaleTransform(1, 1);
        readonly List<BitmapSource> idle, walk;
        readonly DispatcherTimer frameTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(160) };
        List<BitmapSource> current;
        int frame;
        bool walking;
        int walkDir;

        public SkinView(Mood mood)
        {
            Width = 124;
            Height = 149;
            Stretch = Stretch.Uniform;
            var tg = new TransformGroup();
            tg.Children.Add(flip);
            tg.Children.Add(jump);
            img.RenderTransformOrigin = new Point(.5, .5);
            img.RenderTransform = tg;
            var holder = new Grid { Width = 200, Height = 240 };
            holder.Children.Add(img);
            Child = holder;

            string state = mood switch { Mood.Happy => "happy", Mood.Tired => "tired", Mood.Sleep => "sleep", _ => "waiting" };
            idle = Skins.Load(state);
            walk = Skins.Load("walk");
            current = idle;
            if (current.Count > 0) img.Source = current[0];

            frameTimer.Tick += (s, e) =>
            {
                if (current.Count <= 1) return;
                frame = (frame + 1) % current.Count;
                img.Source = current[frame];
            };
            Loaded += (s, e) => frameTimer.Start();
            Unloaded += (s, e) => frameTimer.Stop();
        }

        public void SetWalking(bool on, int dir)
        {
            if (on == walking && (!on || dir == walkDir)) return;
            walking = on;
            walkDir = dir;
            current = on && walk.Count > 0 ? walk : idle;
            frame = 0;
            if (current.Count > 0) img.Source = current[0];
            flip.ScaleX = on && dir < 0 ? -1 : 1;   // 圖片面向右邊，往左走就翻轉
        }

        public void Rest(bool on)
        {
            var dur = TimeSpan.FromSeconds(.35);
            var sy = new DoubleAnimation(on ? .92 : 1, dur);
            if (!(img.RenderTransform is TransformGroup tg)) return;
            ScaleTransform sq = null;
            foreach (var t in tg.Children) if (t is ScaleTransform s && !ReferenceEquals(s, flip)) sq = s;
            if (sq == null) { sq = new ScaleTransform(1, 1); tg.Children.Insert(0, sq); }
            sq.BeginAnimation(ScaleTransform.ScaleYProperty, sy);
        }

        public void Jump()
        {
            var k = new DoubleAnimationUsingKeyFrames { Duration = TimeSpan.FromSeconds(.5) };
            k.KeyFrames.Add(new EasingDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.Zero)));
            k.KeyFrames.Add(new EasingDoubleKeyFrame(-26, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(.22)), new QuadraticEase { EasingMode = EasingMode.EaseOut }));
            k.KeyFrames.Add(new EasingDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(.44)), new QuadraticEase { EasingMode = EasingMode.EaseIn }));
            k.KeyFrames.Add(new EasingDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(.5))));
            jump.BeginAnimation(TranslateTransform.YProperty, k);
        }
    }
}
