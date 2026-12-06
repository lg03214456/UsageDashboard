using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace UsageBuddy
{
    /// <summary>每日 token 用量（讀本機的 Claude Code、Codex 紀錄檔，以及 agy 狀態列累計的 AGV 用量）。</summary>
    public static class UsageStats
    {
        public class Day
        {
            public DateTime Date;
            public long Claude;
            public long Codex;
            public long Agv;     // Antigravity（從 agy 狀態列累計）
        }

        public static List<Day> Load(int days)
        {
            var map = new Dictionary<DateTime, Day>();
            var since = DateTime.Today.AddDays(-(days - 1));
            for (var d = since; d <= DateTime.Today; d = d.AddDays(1)) map[d] = new Day { Date = d };

            try { LoadClaude(map, since); } catch { }
            try { LoadCodex(map, since); } catch { }
            try
            {
                foreach (var kv in AntigravityReader.ReadDailyTokens())
                    if (DateTime.TryParseExact(kv.Key, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture,
                            System.Globalization.DateTimeStyles.None, out var d) && map.TryGetValue(d, out var day))
                        day.Agv += kv.Value;
            }
            catch { }
            return map.Values.OrderBy(x => x.Date).ToList();
        }

        static void LoadClaude(Dictionary<DateTime, Day> map, DateTime since)
        {
            var dirs = new[]
            {
                Path.Combine(AppPaths.ClaudeHome, "projects"),
                Path.Combine(AppPaths.Home, ".config", "claude", "projects")
            }.Where(Directory.Exists).Distinct(StringComparer.OrdinalIgnoreCase);

            var seen = new HashSet<string>();
            foreach (var dir in dirs)
            foreach (var file in new DirectoryInfo(dir).EnumerateFiles("*.jsonl", SearchOption.AllDirectories))
            {
                if (file.LastWriteTime < since) continue;
                foreach (var line in ReadLines(file.FullName))
                {
                    if (!line.Contains("\"usage\"")) continue;
                    try
                    {
                        using var doc = JsonDocument.Parse(line);
                        var o = doc.RootElement;
                        if (!JsonUtil.TryGet(o, "message", out var msg) || !JsonUtil.TryGet(msg, "usage", out var u)) continue;
                        var ts = JsonUtil.Epoch(o, "timestamp");
                        if (ts == null) continue;
                        var date = DateTimeOffset.FromUnixTimeSeconds(ts.Value).LocalDateTime.Date;
                        if (!map.TryGetValue(date, out var day)) continue;

                        // 同一則回應可能被記錄多次，用 message.id + requestId 去重
                        var key = (JsonUtil.Str(msg, "id") ?? "") + ":" + (JsonUtil.Str(o, "requestId") ?? "");
                        if (key != ":" && !seen.Add(key)) continue;

                        long t = (long)((JsonUtil.Num(u, "input_tokens") ?? 0) + (JsonUtil.Num(u, "output_tokens") ?? 0)
                                      + (JsonUtil.Num(u, "cache_creation_input_tokens") ?? 0) + (JsonUtil.Num(u, "cache_read_input_tokens") ?? 0));
                        day.Claude += t;
                    }
                    catch { }
                }
            }
        }

        static void LoadCodex(Dictionary<DateTime, Day> map, DateTime since)
        {
            var days = (int)(DateTime.Today - since).TotalDays + 2;
            foreach (var file in LimitsReader.RecentCodexFiles(days))
            {
                long prevTotal = 0;
                foreach (var line in ReadLines(file.FullName))
                {
                    if (!line.Contains("\"token_count\"")) continue;
                    try
                    {
                        using var doc = JsonDocument.Parse(line);
                        var o = doc.RootElement;
                        if (!JsonUtil.TryGet(o, "payload", out var p) || !JsonUtil.TryGet(p, "info", out var info)) continue;
                        if (!JsonUtil.TryGet(info, "total_token_usage", out var tot)) continue;
                        long total = (long)(JsonUtil.Num(tot, "total_tokens")
                                            ?? (JsonUtil.Num(tot, "input_tokens") ?? 0) + (JsonUtil.Num(tot, "output_tokens") ?? 0));
                        // 用累計值的差額計算，避免重複事件被算兩次
                        long delta = total - prevTotal;
                        if (delta <= 0) { if (total < prevTotal) prevTotal = total; continue; }
                        prevTotal = total;

                        var ts = JsonUtil.Epoch(o, "timestamp");
                        if (ts == null) continue;
                        var date = DateTimeOffset.FromUnixTimeSeconds(ts.Value).LocalDateTime.Date;
                        if (map.TryGetValue(date, out var day)) day.Codex += delta;
                    }
                    catch { }
                }
            }
        }

        static IEnumerable<string> ReadLines(string path)
        {
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var sr = new StreamReader(fs);
            string line;
            while ((line = sr.ReadLine()) != null) yield return line;
        }

        public static string Fmt(long n)
        {
            if (n >= 1_000_000_000) return (n / 1e9).ToString("0.00") + "B";
            if (n >= 1_000_000) return (n / 1e6).ToString("0.0") + "M";
            if (n >= 1_000) return (n / 1e3).ToString("0.0") + "K";
            return n.ToString();
        }
    }
}
