using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;

namespace UsageBuddy
{
    /// <summary>
    /// 額度歷史紀錄：%APPDATA%\UsageBuddy\history.jsonl，一行一筆。
    /// 用來畫折線圖、預測額度什麼時候用完、產生使用報表。檔案太大時只保留最近 35 天。
    /// </summary>
    public static class History
    {
        public class Pt
        {
            public long T { get; set; }          // 資料時間（Unix 秒）
            public string P { get; set; }        // claude / codex
            public double F { get; set; } = -1;  // 5 小時已用 %（-1 = 沒有）
            public long? FR { get; set; }        // 5 小時重置時間
            public double W { get; set; } = -1;  // 每週已用 %
            public long? WR { get; set; }        // 每週重置時間
        }

        public class Prediction
        {
            public bool RunsOut;      // 重置前會不會用完
            public TimeSpan Eta;      // 多久後用完（RunsOut 才有意義）
            public string Text;
        }

        static string FilePath => Path.Combine(AppPaths.DataDir, "history.jsonl");
        static readonly Dictionary<string, long> lastAdded = new Dictionary<string, long>();
        static readonly object Lock = new object();
        static List<Pt> cache;
        static DateTime cacheTime = DateTime.MinValue;

        /// <summary>有新資料才記一筆（同一個資料時間不重複記）。</summary>
        public static void Add(string provider, ProviderLimits p)
        {
            if (p == null || p.CapturedAt <= 0) return;
            lock (Lock)
            {
                if (lastAdded.TryGetValue(provider, out var t) && t == p.CapturedAt) return;
                if (!lastAdded.ContainsKey(provider))
                {
                    // 程式剛啟動：看檔案裡最後一筆，避免重複記
                    var last = LoadAll().LastOrDefault(x => x.P == provider);
                    if (last != null && last.T == p.CapturedAt) { lastAdded[provider] = p.CapturedAt; return; }
                }
                lastAdded[provider] = p.CapturedAt;
                var pt = new Pt
                {
                    T = p.CapturedAt, P = provider,
                    F = p.FiveHour?.Used ?? -1, FR = p.FiveHour?.ResetsAt,
                    W = p.Week?.Used ?? -1, WR = p.Week?.ResetsAt
                };
                try
                {
                    File.AppendAllText(FilePath, JsonSerializer.Serialize(pt) + "\n", new UTF8Encoding(false));
                    cache?.Add(pt);   // 直接加進記憶體，不用整個檔案重讀
                    Prune();
                }
                catch (Exception ex) { ErrorLog.Write("寫入額度歷史", ex); }
            }
        }

        /// <summary>檔案超過 2 MB 時，只留最近 35 天（使用報表最多看 30 天）。</summary>
        static void Prune()
        {
            var fi = new FileInfo(FilePath);
            if (!fi.Exists || fi.Length < 2 * 1024 * 1024) return;
            long since = DateTimeOffset.UtcNow.ToUnixTimeSeconds() - 35 * 86400;
            var keep = LoadAll().Where(x => x.T >= since).Select(x => JsonSerializer.Serialize(x));
            File.WriteAllText(FilePath, string.Join("\n", keep) + "\n", new UTF8Encoding(false));
            cache = null;
        }

        static List<Pt> LoadAll()
        {
            if (cache != null && (DateTime.Now - cacheTime).TotalMinutes < 30) return cache;
            var list = new List<Pt>();
            try
            {
                if (File.Exists(FilePath))
                    foreach (var line in File.ReadAllLines(FilePath))
                    {
                        if (string.IsNullOrWhiteSpace(line)) continue;
                        try { var p = JsonSerializer.Deserialize<Pt>(line); if (p != null) list.Add(p); } catch { }
                    }
            }
            catch { }
            cache = list.OrderBy(x => x.T).ToList();
            cacheTime = DateTime.Now;
            return cache;
        }

        public static List<Pt> Load(string provider, long sinceUnix)
        {
            lock (Lock) return LoadAll().Where(x => x.P == provider && x.T >= sinceUnix).ToList();
        }

        /// <summary>
        /// 用同一個重置週期裡的紀錄算出用量速度，預測重置前會不會用完。
        /// 資料不夠（少於 2 筆、或間隔太短）時回傳 null。
        /// </summary>
        public static Prediction Predict(string provider, LimitWindow w, bool fiveHour, long capturedAt)
        {
            if (w == null || w.IsReset || w.ResetsAt == null) return null;
            long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            long window = fiveHour ? 5 * 3600 : 24 * 3600;   // 每週額度只看最近一天的速度
            var pts = Load(provider, now - window)
                .Where(x => fiveHour ? x.F >= 0 && x.FR.HasValue && Math.Abs(x.FR.Value - w.ResetsAt.Value) < 600
                                     : x.W >= 0 && x.WR.HasValue && Math.Abs(x.WR.Value - w.ResetsAt.Value) < 600)
                .Select(x => (t: (double)x.T, u: fiveHour ? x.F : x.W))
                .ToList();
            if (pts.Count < 2) return null;
            double span = pts.Last().t - pts.First().t;
            if (span < (fiveHour ? 600 : 3 * 3600)) return null;

            // 最小平方法算斜率：每小時用掉幾 %
            double mt = pts.Average(p => p.t), mu = pts.Average(p => p.u);
            double num = pts.Sum(p => (p.t - mt) * (p.u - mu)), den = pts.Sum(p => (p.t - mt) * (p.t - mt));
            if (den <= 0) return null;
            double ratePerHour = num / den * 3600;

            double untilReset = (w.ResetsAt.Value - now) / 3600.0;
            if (ratePerHour < 0.3)
                return new Prediction { RunsOut = false, Text = "用得很少，重置前很夠用 ✓" };

            double hoursLeft = (100 - w.Used) / ratePerHour - (now - capturedAt) / 3600.0;
            if (hoursLeft <= 0)
                return new Prediction { RunsOut = true, Eta = TimeSpan.Zero, Text = "照目前速度，可能已經快用完了" };
            if (hoursLeft >= untilReset)
                return new Prediction { RunsOut = false, Text = "照目前速度，重置前夠用 ✓" };
            var eta = TimeSpan.FromHours(hoursLeft);
            return new Prediction { RunsOut = true, Eta = eta, Text = "照目前速度，約 " + Ui.Duration(eta) + "後用完" };
        }

        /// <summary>折線圖用：最近 N 小時，5 小時額度的剩餘 %。</summary>
        public static List<(long t, double remaining)> FiveHourSeries(string provider, int hours)
        {
            long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            return Load(provider, now - hours * 3600)
                .Where(x => x.F >= 0)
                .Select(x => (x.T, Math.Max(0, Math.Min(100, 100 - x.F))))
                .ToList();
        }
    }
}
