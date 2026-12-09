using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;

namespace UsageBuddy
{
    public static class LimitsReader
    {
        // ---------- Claude：讀狀態列模式存下來的檔案 ----------
        public static ProviderLimits ReadClaude()
        {
            try
            {
                var f = AppPaths.ClaudeLimitsFile;
                if (!File.Exists(f)) return null;
                using var doc = JsonDocument.Parse(File.ReadAllText(f));
                var r = doc.RootElement;
                LimitWindow W(string key)
                {
                    if (!JsonUtil.TryGet(r, key, out var e)) return null;
                    var used = JsonUtil.Num(e, "used");
                    return used == null ? null : new LimitWindow { Used = used.Value, ResetsAt = JsonUtil.Epoch(e, "resets_at") };
                }
                var p = new ProviderLimits
                {
                    FiveHour = W("five_hour"),
                    Week = W("seven_day"),
                    CapturedAt = (long)(JsonUtil.Num(r, "captured_at") ?? 0)
                };
                return (p.FiveHour == null && p.Week == null) ? null : p;
            }
            catch { return null; }
        }

        // ---------- Codex：讀 ~/.codex/sessions 最新的 rate_limits ----------
        // 快取：最新的紀錄檔沒有變動（路徑、大小、修改時間都一樣）就直接用上次的結果，
        // 不用每 15 秒重新讀檔、解析 JSON
        static string cacheKey;
        static ProviderLimits cacheValue;
        static readonly object cacheLock = new object();

        public static ProviderLimits ReadCodex()
        {
            try
            {
                var files = RecentCodexFiles(10).Take(25).ToList();
                var newest = files.FirstOrDefault();
                string key = newest == null ? "" : newest.FullName + "|" + newest.Length + "|" + newest.LastWriteTimeUtc.Ticks;
                lock (cacheLock) if (key == cacheKey && cacheValue != null) return cacheValue;
                foreach (var file in files)
                {
                    var result = LastRateLimits(file);
                    if (result != null)
                    {
                        lock (cacheLock) { cacheKey = key; cacheValue = result; }
                        return result;
                    }
                }
            }
            catch { }
            return null;
        }

        /// <summary>最近 N 天的 Codex session 檔，新到舊。</summary>
        public static IEnumerable<FileInfo> RecentCodexFiles(int days)
        {
            var root = Path.Combine(AppPaths.CodexHome, "sessions");
            if (!Directory.Exists(root)) return Enumerable.Empty<FileInfo>();
            var since = DateTime.Now.AddDays(-days);
            // Codex 依日期分資料夾（sessions\年\月\日），只掃最近 N 天的資料夾，不用每次走遍全部歷史
            var dirs = new List<string>();
            for (int i = 0; i <= days; i++)
            {
                var d = DateTime.Now.AddDays(-i);
                var p = Path.Combine(root, d.ToString("yyyy"), d.ToString("MM"), d.ToString("dd"));
                if (Directory.Exists(p)) dirs.Add(p);
            }
            if (dirs.Count == 0) dirs.Add(root);   // 格式不同（舊版 Codex）時退回全部掃描
            return dirs
                .SelectMany(p => new DirectoryInfo(p).EnumerateFiles("*.jsonl", p == root ? SearchOption.AllDirectories : SearchOption.TopDirectoryOnly))
                .Where(f => f.LastWriteTime >= since)
                .OrderByDescending(f => f.LastWriteTime);
        }

        static ProviderLimits LastRateLimits(FileInfo file)
        {
            foreach (var line in ReadTailLines(file.FullName, 1024 * 1024).Reverse())
            {
                if (!line.Contains("\"rate_limits\"")) continue;
                try
                {
                    using var doc = JsonDocument.Parse(line);
                    var o = doc.RootElement;
                    JsonElement rl;
                    if (!(JsonUtil.TryGet(o, "payload", out var payload) && JsonUtil.TryGet(payload, "rate_limits", out rl))
                        && !JsonUtil.TryGet(o, "rate_limits", out rl)) continue;

                    long ts = JsonUtil.Epoch(o, "timestamp") ?? new DateTimeOffset(file.LastWriteTimeUtc).ToUnixTimeSeconds();

                    (LimitWindow w, double? minutes) Win(string key)
                    {
                        if (!JsonUtil.TryGet(rl, key, out var e)) return (null, null);
                        var used = JsonUtil.Num(e, "used_percent") ?? JsonUtil.Num(e, "usedPercent");
                        if (used == null) return (null, null);
                        long? resets = JsonUtil.Epoch(e, "resets_at") ?? JsonUtil.Epoch(e, "resetsAt");
                        var inSec = JsonUtil.Num(e, "resets_in_seconds");
                        if (resets == null && inSec != null) resets = ts + (long)inSec.Value;
                        var mins = JsonUtil.Num(e, "window_minutes") ?? JsonUtil.Num(e, "windowDurationMins");
                        return (new LimitWindow { Used = used.Value, ResetsAt = resets }, mins);
                    }

                    var a = Win("primary");
                    var b = Win("secondary");
                    if (a.w == null && b.w == null) continue;

                    // 依視窗長度判斷哪個是 5 小時、哪個是每週；判斷不了就照 primary / secondary
                    LimitWindow five = a.w, week = b.w;
                    if (a.minutes >= 1440 && (b.minutes == null || b.minutes < 1440)) { five = b.w; week = a.w; }

                    return new ProviderLimits { FiveHour = five, Week = week, CapturedAt = ts };
                }
                catch { }
            }
            return null;
        }

        /// <summary>讀檔案最後 maxBytes 的內容（Codex 可能正在寫入，所以要共用讀取）。</summary>
        public static IEnumerable<string> ReadTailLines(string path, int maxBytes)
        {
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            long start = Math.Max(0, fs.Length - maxBytes);
            fs.Seek(start, SeekOrigin.Begin);
            using var sr = new StreamReader(fs, Encoding.UTF8);
            var text = sr.ReadToEnd();
            var lines = text.Split('\n');
            // 從檔案中間開始讀時，第一行可能不完整，丟掉
            return (start > 0 ? lines.Skip(1) : lines).Select(l => l.TrimEnd('\r')).Where(l => l.Length > 0).ToList();
        }
    }
}
