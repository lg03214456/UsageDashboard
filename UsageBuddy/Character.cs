using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace UsageBuddy
{
    public enum Mood { Waiting, Happy, Tired, Sleep }

    /// <summary>
    /// 原創角色「小額」（Q 版動漫風耳機女孩），會動。
    /// 座標系統 200×240，跟設計稿的 SVG 一致，最後用 Viewbox 縮放。
    /// </summary>
    public class CharacterView : Viewbox, ICharacter
    {
        const string SKIN = "#FFE9DC", SKIN2 = "#F7D2C0", HAIR = "#7A5240", HAIR2 = "#A5755C", HAIRD = "#5E3D30";
        const string HOOD = "#F8CAD6", HOOD2 = "#ECAABD", PHONE = "#FFFAF4", PHONE2 = "#F3A8BB", DARK = "#3A2730";

        readonly Canvas root = new Canvas { Width = 200, Height = 240 };
        readonly TranslateTransform jump = new TranslateTransform();
        readonly ScaleTransform restScale = new ScaleTransform(1, 1, 100, 236);
        bool resting;
        readonly Canvas eyesOpen = new Canvas { Width = 200, Height = 240 };
        readonly Canvas eyesClosed = new Canvas { Width = 200, Height = 240, Visibility = Visibility.Collapsed };
        readonly DispatcherTimer blinkTimer = new DispatcherTimer();
        readonly Random rnd = new Random();
        readonly Mood mood;

        // 走路用
        readonly TranslateTransform hop = new TranslateTransform();
        readonly TranslateTransform stepBob = new TranslateTransform();
        readonly RotateTransform lean = new RotateTransform(0, 100, 230);
        readonly TranslateTransform footL = new TranslateTransform(), footR = new TranslateTransform();
        readonly TranslateTransform pawL = new TranslateTransform(), pawR = new TranslateTransform();
        AnimationTimeline hopAnim;
        bool walking;
        int walkDir;

        /// <param name="remaining">最低剩餘 %（沒有資料時為 null）</param>
        public CharacterView(Mood mood, Brush light, double? remaining, bool longHair)
        {
            this.mood = mood;
            Width = 124;
            Height = 149;
            Stretch = Stretch.Uniform;
            Child = root;
            var rootTg = new TransformGroup();
            rootTg.Children.Add(restScale);
            rootTg.Children.Add(jump);
            root.RenderTransform = rootTg;

            root.Children.Add(Ell(100, 234, 36, 5, "#4D000000"));

            // 整個人：傾斜 + 各狀態的身體動作
            double angle = mood == Mood.Sleep ? -8 : mood == Mood.Happy ? 4 : 0;
            double oy = mood == Mood.Sleep ? 160 : 200;
            var tilt = new RotateTransform(angle, 100, oy);
            var breathe = new ScaleTransform(1, 1, 100, 230);
            var tg = new TransformGroup();
            tg.Children.Add(breathe);
            tg.Children.Add(tilt);
            tg.Children.Add(lean);
            tg.Children.Add(hop);
            tg.Children.Add(stepBob);
            var g = new Canvas { Width = 200, Height = 240, RenderTransform = tg };
            root.Children.Add(g);

            if (mood == Mood.Happy)
            {
                var k = new DoubleAnimationUsingKeyFrames { RepeatBehavior = RepeatBehavior.Forever, Duration = TimeSpan.FromSeconds(2.2) };
                k.KeyFrames.Add(new EasingDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.Zero)));
                k.KeyFrames.Add(new EasingDoubleKeyFrame(-9, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(.22)), new QuadraticEase { EasingMode = EasingMode.EaseOut }));
                k.KeyFrames.Add(new EasingDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(.44)), new QuadraticEase { EasingMode = EasingMode.EaseIn }));
                k.KeyFrames.Add(new EasingDoubleKeyFrame(-5, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(.62)), new QuadraticEase { EasingMode = EasingMode.EaseOut }));
                k.KeyFrames.Add(new EasingDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(.8)), new QuadraticEase { EasingMode = EasingMode.EaseIn }));
                k.KeyFrames.Add(new EasingDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(2.2))));
                hopAnim = k;
                hop.BeginAnimation(TranslateTransform.YProperty, k);
            }
            else if (mood == Mood.Tired)
            {
                Loop(tilt, RotateTransform.AngleProperty, -2, 2, 2.4);
            }
            else if (mood == Mood.Sleep)
            {
                Loop(breathe, ScaleTransform.ScaleYProperty, 1, 1.025, 1.8);
            }

            // ---- 長雙馬尾（會擺動）----
            if (longHair)
            {
                g.Children.Add(Sway(P("M48 56 C18 94 16 162 28 216 C32 228 50 226 50 212 C42 168 44 116 62 72 Z", HAIR), 55, 64, -3, 3, 2.6, 0));
                g.Children.Add(Sway(P("M152 56 C182 94 184 162 172 216 C168 228 150 226 150 212 C158 168 156 116 138 72 Z", HAIR), 145, 64, 3, -3, 2.6, 0));
                g.Children.Add(S("M38 104 C30 146 32 184 38 208 M162 104 C170 146 168 184 162 208", HAIR2, 2.5));
            }

            // ---- 丸子頭 ----
            foreach (var cx in new[] { 54.0, 146.0 })
            {
                g.Children.Add(Ell(cx, 46, 18, 18, HAIR));
                g.Children.Add(S($"M{cx - 9} 38 Q{cx} 31 {cx + 9} 38", HAIR2, 2.5));
            }

            // ---- 後面的頭髮 ----
            g.Children.Add(P("M38 100 C34 40 166 40 162 100 C166 126 162 146 152 154 C148 144 142 148 136 154 L64 154 C58 148 52 144 48 154 C38 146 34 126 38 100 Z", HAIRD));

            // ---- 身體（Q 版比例）----
            var body = new Canvas { Width = 200, Height = 240, RenderTransform = new ScaleTransform(.82, .82, 100, 172) };
            g.Children.Add(body);
            var fl = Ell(88, 228, 11, 6, HOOD2); fl.RenderTransform = footL; body.Children.Add(fl);
            var fr = Ell(112, 228, 11, 6, HOOD2); fr.RenderTransform = footR; body.Children.Add(fr);
            body.Children.Add(P("M66 226 C64 190 78 166 100 166 C122 166 136 190 134 226 Z", HOOD));
            body.Children.Add(S("M84 168 Q100 184 116 168", HOOD2, 3));
            body.Children.Add(Ell(93, 190, 2.5, 2.5, "#FFFFFF"));
            body.Children.Add(Ell(107, 190, 2.5, 2.5, "#FFFFFF"));

            // 額度卡
            body.Children.Add(R(72, 194, 56, 26, 8, "#1E232D"));
            body.Children.Add(R(79, 208, 42, 5, 2.5, "#3A4252"));
            if (remaining.HasValue && remaining.Value > 0)
                body.Children.Add(R(79, 208, Math.Max(3, 42 * remaining.Value / 100), 5, 2.5, light));
            Place(body, new TextBlock
            {
                Text = remaining.HasValue ? Math.Round(remaining.Value) + "%" : "--",
                FontSize = 7.5, FontWeight = FontWeights.Bold, Foreground = B("#E8ECF2"),
                Width = 56, TextAlignment = TextAlignment.Center
            }, 72, 196);

            // 手（開心時舉手比 YA，會揮）
            if (mood == Mood.Happy)
            {
                var arm = new Canvas { Width = 200, Height = 240 };
                arm.Children.Add(S("M72 184 Q56 172 48 150", HOOD, 17));
                arm.Children.Add(S("M44 144 L38 124 M50 143 L51 123", SKIN, 5.5));
                arm.Children.Add(Ell(47, 148, 6.5, 6.5, SKIN));
                body.Children.Add(Sway(arm, 72, 184, -6, 6, .5, 0));
                body.Children.Add(Paw(128, 126, pawR));
            }
            else
            {
                body.Children.Add(Paw(72, 74, pawL));
                body.Children.Add(Paw(128, 126, pawR));
            }

            // ---- 頭 ----
            g.Children.Add(Ell(100, 98, 62, 56, SKIN));
            g.Children.Add(S("M48 116 Q100 160 152 116", SKIN2, 2, .6));
            g.Children.Add(P("M38 104 C36 56 66 36 100 36 C134 36 164 56 162 104 L154 90 L150 102 L140 80 L132 98 L120 76 L112 96 L100 72 L88 96 L80 76 L68 98 L60 80 L50 102 L46 90 Z", HAIR));
            g.Children.Add(S("M52 66 C64 50 84 44 100 44", HAIR2, 3.5));
            g.Children.Add(S("M70 52 Q100 40 130 52", "#FFFFFF", 4, .35));
            g.Children.Add(P("M40 96 C36 120 40 140 48 150 C50 134 50 116 52 100 Z", HAIR));
            g.Children.Add(P("M160 96 C164 120 160 140 152 150 C150 134 150 116 148 100 Z", HAIR));
            // 呆毛（一直晃）
            g.Children.Add(Sway(P("M100 38 C92 20 110 12 116 24 C110 20 102 24 105 38", HAIR), 103, 38, -8, 8, mood == Mood.Sleep ? 2.4 : 1.1, 0));

            // ---- 耳機 ----
            g.Children.Add(S("M40 104 C36 36 164 36 160 104", PHONE, 8));
            foreach (var cx in new[] { 38.0, 162.0 })
            {
                g.Children.Add(Ell(cx, 110, 12, 16, PHONE));
                g.Children.Add(Ell(cx, 110, 6.5, 10, PHONE2));
            }
            g.Children.Add(Star(162, 110, 4, "#FFFFFF"));

            // ---- 季節裝扮：12/15～12/31 戴聖誕帽 ----
            if (Festive) ChristmasHat(g);

            // ---- 天線（額度燈，呼吸閃爍）----
            if (mood == Mood.Sleep)
            {
                g.Children.Add(S("M171 100 Q186 90 188 106", "#C9B9AD", 2.5));
                var l = Ell(188, 109, 4.5, 4.5, light);
                Loop(l, OpacityProperty, 1, .35, 1.6);
                g.Children.Add(l);
            }
            else
            {
                double tx = mood == Mood.Happy ? 180 : 183, ty = mood == Mood.Happy ? 76 : 84;
                g.Children.Add(S($"M171 98 L{tx} {ty}", "#C9B9AD", 2.5));
                var glow = Ell(tx, ty, 10, 10, light, .3);
                Loop(glow, OpacityProperty, .45, .1, 1.2);
                g.Children.Add(glow);
                g.Children.Add(Ell(tx, ty, 5, 5, light));
            }

            // ---- 臉 ----
            Blush(g, mood == Mood.Happy ? .85 : .55);
            g.Children.Add(Ell(100, 121, 1.2, 1.2, SKIN2));
            g.Children.Add(eyesOpen);
            g.Children.Add(eyesClosed);

            switch (mood)
            {
                case Mood.Happy:
                    EyeOpen(eyesOpen, 76, 108);
                    ClosedEye(eyesClosed, 76, 110);
                    g.Children.Add(S("M112 110 Q124 98 136 110", DARK, 4));      // 眨眼的右眼
                    g.Children.Add(S("M135 108 L140 104", DARK, 3));
                    g.Children.Add(P("M92 128 Q100 142 108 128 Z", "#B8505A"));
                    g.Children.Add(Ell(100, 135, 4.5, 2.6, "#FF9AA8"));
                    g.Children.Add(Twinkle(Star(176, 46, 7, "#FFE07A"), 0));
                    g.Children.Add(Twinkle(Star(26, 86, 5, "#FFE07A"), .4));
                    g.Children.Add(Twinkle(Star(170, 140, 4.5, "#FFE07A"), .8));
                    g.Children.Add(Twinkle(Star(30, 132, 3.5, "#FFB3C6"), 1.2));
                    break;

                case Mood.Tired:
                    foreach (var x in new[] { 76.0, 124.0 })
                    {
                        var lid = new Canvas { Width = 200, Height = 240, Clip = new RectangleGeometry(new Rect(x - 20, 106, 40, 30)) };
                        EyeOpen(lid, x, 110);
                        eyesOpen.Children.Add(lid);
                        eyesOpen.Children.Add(S($"M{x - 13} 106 Q{x} 103 {x + 13} 106", DARK, 3.5));
                        ClosedEye(eyesClosed, x, 111);
                    }
                    g.Children.Add(S("M93 132 Q96.5 128 100 132 Q103.5 136 107 132", DARK, 2.5));
                    // 冷汗往下滴
                    var drop = P("M148 70 Q141 84 148 89 Q155 84 148 70 Z", "#8FD3FF");
                    var fall = new TranslateTransform();
                    drop.RenderTransform = fall;
                    var fallAnim = new DoubleAnimation(0, 14, TimeSpan.FromSeconds(1.6)) { RepeatBehavior = RepeatBehavior.Forever, EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseIn } };
                    fall.BeginAnimation(TranslateTransform.YProperty, fallAnim);
                    drop.BeginAnimation(OpacityProperty, new DoubleAnimation(1, 0, TimeSpan.FromSeconds(1.6)) { RepeatBehavior = RepeatBehavior.Forever });
                    g.Children.Add(drop);
                    break;

                case Mood.Sleep:
                    foreach (var x in new[] { 76.0, 124.0 })
                        ClosedEye(g, x, 110);
                    g.Children.Add(S("M96 131 Q100 134 104 131", "#B8505A", 2.5));
                    // 鼻涕泡泡一脹一縮
                    var bubble = new Canvas { Width = 200, Height = 240 };
                    bubble.Children.Add(new Ellipse { Width = 15, Height = 15, Fill = B("#BFE6FF"), Opacity = .75, Stroke = B("#8FC9EE"), StrokeThickness = 1.2 }.At(104.5, 117.5));
                    bubble.Children.Add(Ell(110, 123, 2, 2, "#FFFFFF"));
                    var bs = new ScaleTransform(1, 1, 106, 125);
                    bubble.RenderTransform = bs;
                    Loop(bs, ScaleTransform.ScaleXProperty, .6, 1.2, 1.8);
                    Loop(bs, ScaleTransform.ScaleYProperty, .6, 1.2, 1.8);
                    g.Children.Add(bubble);
                    break;

                default: // 等待資料
                    EyeOpen(eyesOpen, 76, 108);
                    EyeOpen(eyesOpen, 124, 108);
                    ClosedEye(eyesClosed, 76, 110);
                    ClosedEye(eyesClosed, 124, 110);
                    g.Children.Add(S("M94 130 Q100 134 106 130", DARK, 2.5));
                    break;
            }

            // Zz 往上飄
            if (mood == Mood.Sleep)
            {
                root.Children.Add(FloatUp(new TextBlock { Text = "Z", FontSize = 20, FontWeight = FontWeights.Bold, Foreground = B("#C3CAD6") }, 150, 14, 0));
                root.Children.Add(FloatUp(new TextBlock { Text = "z", FontSize = 14, FontWeight = FontWeights.Bold, Foreground = B("#C3CAD6") }, 168, 4, 1.2));
            }

            // 眨眼：每 2.5～5.5 秒一次
            if (mood != Mood.Sleep)
            {
                blinkTimer.Tick += (s, e) => { if (!resting) Blink(); else ScheduleBlink(); };
                Loaded += (s, e) => { ScheduleBlink(); blinkTimer.Start(); };
                Unloaded += (s, e) => blinkTimer.Stop();
            }
        }

        // ---------------- 走路 ----------------

        static Canvas Paw(double cx, double hx, TranslateTransform t)
        {
            var c = new Canvas { Width = 200, Height = 240, RenderTransform = t };
            c.Children.Add(Ell(cx, 208, 10, 10, HOOD));
            c.Children.Add(Ell(hx, 209, 5, 5, SKIN));
            return c;
        }

        /// <summary>開始 / 停止走路動作。dir：-1 往左、1 往右。</summary>
        public void SetWalking(bool on, int dir)
        {
            if (on == walking && (!on || dir == walkDir)) return;
            walking = on;
            walkDir = dir;

            if (on)
            {
                hop.BeginAnimation(TranslateTransform.YProperty, null);
                hop.Y = 0;
                Step(footL, 0);
                Step(footR, .3);
                stepBob.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(0, -3, TimeSpan.FromSeconds(.15))
                {
                    AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever,
                    EasingFunction = new SineEase { EasingMode = EasingMode.EaseOut }
                });
                pawL.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(-4, 4, TimeSpan.FromSeconds(.3)) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever });
                pawR.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(4, -4, TimeSpan.FromSeconds(.3)) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever });
                lean.BeginAnimation(RotateTransform.AngleProperty, new DoubleAnimation(dir * 5, TimeSpan.FromSeconds(.2)));
            }
            else
            {
                foreach (var t in new[] { footL, footR, stepBob })
                {
                    t.BeginAnimation(TranslateTransform.YProperty, null);
                    t.Y = 0;
                }
                foreach (var t in new[] { pawL, pawR })
                {
                    t.BeginAnimation(TranslateTransform.XProperty, null);
                    t.X = 0;
                }
                lean.BeginAnimation(RotateTransform.AngleProperty, new DoubleAnimation(0, TimeSpan.FromSeconds(.25)));
                if (hopAnim != null) hop.BeginAnimation(TranslateTransform.YProperty, hopAnim);
            }
        }

        /// <summary>一隻腳：抬起 → 放下 → 停一下，0.6 秒一輪。</summary>
        static void Step(TranslateTransform foot, double delay)
        {
            var k = new DoubleAnimationUsingKeyFrames
            {
                Duration = TimeSpan.FromSeconds(.6),
                RepeatBehavior = RepeatBehavior.Forever,
                BeginTime = TimeSpan.FromSeconds(delay)
            };
            k.KeyFrames.Add(new EasingDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.Zero)));
            k.KeyFrames.Add(new EasingDoubleKeyFrame(-7, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(.15)), new QuadraticEase { EasingMode = EasingMode.EaseOut }));
            k.KeyFrames.Add(new EasingDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(.3)), new QuadraticEase { EasingMode = EasingMode.EaseIn }));
            k.KeyFrames.Add(new EasingDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(.6))));
            foot.BeginAnimation(TranslateTransform.YProperty, k);
        }

        // ---------------- 季節 / 休息 ----------------

        /// <summary>12 月 15 日到 31 日，戴聖誕帽。</summary>
        public static bool Festive => DateTime.Now.Month == 12 && DateTime.Now.Day >= 15;

        static void ChristmasHat(Canvas g)
        {
            g.Children.Add(P("M66 52 C80 20 120 4 152 14 C140 22 134 34 136 52 Z", "#D93A3A"));
            g.Children.Add(S("M86 40 C100 24 120 16 140 16", "#F06A6A", 3, .7));
            var brim = new Rectangle { Width = 82, Height = 14, RadiusX = 7, RadiusY = 7, Fill = B("#FFFFFF"), RenderTransform = new RotateTransform(-4, 41, 7) };
            Canvas.SetLeft(brim, 60);
            Canvas.SetTop(brim, 44);
            g.Children.Add(brim);
            g.Children.Add(Ell(153, 14, 8, 8, "#FFFFFF"));
        }

        /// <summary>坐下來休息：身體往下縮一點、閉上眼睛。</summary>
        public void Rest(bool on)
        {
            if (on == resting) return;
            resting = on;
            if (on) SetWalking(false, 0);
            var dur = TimeSpan.FromSeconds(.35);
            restScale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(on ? .9 : 1, dur));
            restScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(on ? 1.04 : 1, dur));
            if (mood != Mood.Sleep)
            {
                eyesOpen.Visibility = on ? Visibility.Collapsed : Visibility.Visible;
                eyesClosed.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
            }
        }

        // ---------------- 互動動畫 ----------------

        void ScheduleBlink() => blinkTimer.Interval = TimeSpan.FromSeconds(2.5 + rnd.NextDouble() * 3);

        void Blink()
        {
            eyesOpen.Visibility = Visibility.Collapsed;
            eyesClosed.Visibility = Visibility.Visible;
            var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(130) };
            t.Tick += (s, e) =>
            {
                t.Stop();
                eyesOpen.Visibility = Visibility.Visible;
                eyesClosed.Visibility = Visibility.Collapsed;
            };
            t.Start();
            ScheduleBlink();
        }

        /// <summary>被點的時候：開心跳一下、冒出愛心。</summary>
        public void Jump()
        {
            var k = new DoubleAnimationUsingKeyFrames { Duration = TimeSpan.FromSeconds(.5) };
            k.KeyFrames.Add(new EasingDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.Zero)));
            k.KeyFrames.Add(new EasingDoubleKeyFrame(-26, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(.22)), new QuadraticEase { EasingMode = EasingMode.EaseOut }));
            k.KeyFrames.Add(new EasingDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(.44)), new QuadraticEase { EasingMode = EasingMode.EaseIn }));
            k.KeyFrames.Add(new EasingDoubleKeyFrame(-4, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(.47))));
            k.KeyFrames.Add(new EasingDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(.5))));
            jump.BeginAnimation(TranslateTransform.YProperty, k);

            Heart(66, 40, 0, "#FF7896");
            Heart(126, 28, .12, "#FF9AB5");
            Heart(150, 56, .24, "#FF7896");
        }

        void Heart(double x, double y, double delay, string color)
        {
            var h = new Path
            {
                Data = Geometry.Parse("M0 4 C0 0 6 0 6 4 C6 0 12 0 12 4 C12 9 6 12 6 14 C6 12 0 9 0 4 Z"),
                Fill = B(color),
                Opacity = 0
            };
            var tt = new TranslateTransform();
            var st = new ScaleTransform(1.2, 1.2, 6, 7);
            var tg = new TransformGroup();
            tg.Children.Add(st);
            tg.Children.Add(tt);
            h.RenderTransform = tg;
            Canvas.SetLeft(h, x);
            Canvas.SetTop(h, y);
            root.Children.Add(h);

            var begin = TimeSpan.FromSeconds(delay);
            var up = new DoubleAnimation(0, -28, TimeSpan.FromSeconds(1)) { BeginTime = begin, EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut } };
            var fade = new DoubleAnimationUsingKeyFrames { BeginTime = begin, Duration = TimeSpan.FromSeconds(1) };
            fade.KeyFrames.Add(new LinearDoubleKeyFrame(1, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(.1))));
            fade.KeyFrames.Add(new LinearDoubleKeyFrame(1, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(.6))));
            fade.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(1))));
            fade.Completed += (s, e) => root.Children.Remove(h);
            tt.BeginAnimation(TranslateTransform.YProperty, up);
            h.BeginAnimation(OpacityProperty, fade);
        }

        // ---------------- 動畫小工具 ----------------

        static void Loop(IAnimatable target, DependencyProperty prop, double from, double to, double secs, double delay = 0)
        {
            target.BeginAnimation(prop, new DoubleAnimation(from, to, TimeSpan.FromSeconds(secs))
            {
                AutoReverse = true,
                RepeatBehavior = RepeatBehavior.Forever,
                BeginTime = TimeSpan.FromSeconds(delay),
                EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut }
            });
        }

        /// <summary>讓元素繞著 (px, py) 來回擺動。</summary>
        static UIElement Sway(UIElement e, double px, double py, double a1, double a2, double secs, double delay)
        {
            var r = new RotateTransform(0, px, py);
            e.RenderTransform = r;
            Loop(r, RotateTransform.AngleProperty, a1, a2, secs, delay);
            return e;
        }

        static UIElement Twinkle(UIElement e, double delay)
        {
            Loop(e, OpacityProperty, 1, .15, .9, delay);
            return e;
        }

        static UIElement FloatUp(TextBlock t, double x, double y, double delay)
        {
            Canvas.SetLeft(t, x);
            Canvas.SetTop(t, y);
            var tt = new TranslateTransform();
            t.RenderTransform = tt;
            t.Opacity = 0;
            var begin = TimeSpan.FromSeconds(delay);
            tt.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(8, -14, TimeSpan.FromSeconds(2.4)) { BeginTime = begin, RepeatBehavior = RepeatBehavior.Forever });
            var fade = new DoubleAnimationUsingKeyFrames { BeginTime = begin, Duration = TimeSpan.FromSeconds(2.4), RepeatBehavior = RepeatBehavior.Forever };
            fade.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.Zero)));
            fade.KeyFrames.Add(new LinearDoubleKeyFrame(1, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(.5))));
            fade.KeyFrames.Add(new LinearDoubleKeyFrame(1, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(1.6))));
            fade.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(2.4))));
            t.BeginAnimation(OpacityProperty, fade);
            return t;
        }

        // ---------------- 部件 ----------------

        static void EyeOpen(Canvas c, double x, double y)
        {
            c.Children.Add(Ell(x, y, 12, 15, "#FFFFFF"));
            var iris = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) };
            iris.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString("#4B2A6B"), 0));
            iris.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString("#8A5CC0"), .55));
            iris.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString("#E9A8E0"), 1));
            c.Children.Add(new Ellipse { Width = 21, Height = 27, Fill = iris }.At(x - 10.5, y + 1.5 - 13.5));
            c.Children.Add(Ell(x, y + 3, 5, 6.5, "#2A1730"));
            c.Children.Add(S($"M{x - 13} {y - 11} Q{x} {y - 20} {x + 13} {y - 11}", DARK, 4));
            double side = x < 100 ? -1 : 1;
            c.Children.Add(S($"M{x + side * 12} {y - 11} L{x + side * 17} {y - 15}", DARK, 3));
            c.Children.Add(Ell(x - 3.5, y - 5, 4.5, 5.5, "#FFFFFF"));
            c.Children.Add(Ell(x + 4, y + 7, 2.2, 2.2, "#FFFFFF"));
            c.Children.Add(Ell(x + 5, y - 7, 1.3, 1.3, "#FFFFFF", .9));
        }

        static void ClosedEye(Canvas c, double x, double y)
        {
            double side = x < 100 ? -1 : 1;
            c.Children.Add(S($"M{x - 12} {y} Q{x} {y + 9} {x + 12} {y}", DARK, 3.5));
            c.Children.Add(S($"M{x + side * 12} {y} L{x + side * 16} {y - 3}", DARK, 2.5));
        }

        static void Blush(Canvas c, double op)
        {
            foreach (var cx in new[] { 64.0, 136.0 })
            {
                c.Children.Add(Ell(cx, 124, 11, 6, "#FF9FB0", op));
                foreach (var dx in new[] { -5.0, 0, 5 })
                    c.Children.Add(S($"M{cx + dx - 1.5} 126 L{cx + dx + 1.5} 121", "#F07890", 1.4, op));
            }
        }

        static Path Star(double cx, double cy, double r, string color) =>
            P($"M{cx} {cy - r} Q{cx} {cy} {cx + r} {cy} Q{cx} {cy} {cx} {cy + r} Q{cx} {cy} {cx - r} {cy} Q{cx} {cy} {cx} {cy - r} Z", color);

        // ---------------- 繪圖小工具 ----------------

        static SolidColorBrush B(string hex) => Ui.B(hex);

        static Ellipse Ell(double cx, double cy, double rx, double ry, string fill, double opacity = 1) =>
            new Ellipse { Width = rx * 2, Height = ry * 2, Fill = B(fill), Opacity = opacity }.At(cx - rx, cy - ry);

        static Ellipse Ell(double cx, double cy, double rx, double ry, Brush fill, double opacity = 1) =>
            new Ellipse { Width = rx * 2, Height = ry * 2, Fill = fill, Opacity = opacity }.At(cx - rx, cy - ry);

        static Rectangle R(double x, double y, double w, double h, double r, string fill) => R(x, y, w, h, r, B(fill));

        static Rectangle R(double x, double y, double w, double h, double r, Brush fill) =>
            new Rectangle { Width = w, Height = h, RadiusX = r, RadiusY = r, Fill = fill }.At(x, y);

        static Path P(string data, string fill) => new Path { Data = Geometry.Parse(data), Fill = B(fill) };

        static Path S(string data, string stroke, double width, double opacity = 1) => new Path
        {
            Data = Geometry.Parse(data),
            Stroke = B(stroke),
            StrokeThickness = width,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round,
            StrokeLineJoin = PenLineJoin.Round,
            Opacity = opacity
        };

        static void Place(Canvas c, UIElement e, double x, double y)
        {
            Canvas.SetLeft(e, x);
            Canvas.SetTop(e, y);
            c.Children.Add(e);
        }
    }

    static class CanvasExt
    {
        public static T At<T>(this T e, double x, double y) where T : UIElement
        {
            Canvas.SetLeft(e, x);
            Canvas.SetTop(e, y);
            return e;
        }
    }
}
