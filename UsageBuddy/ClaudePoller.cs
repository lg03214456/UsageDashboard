using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;

namespace UsageBuddy
{
    /// <summary>
    /// 在背景執行官方 Claude Code（claude -p，Haiku 模型）回答一句話，
    /// 從輸出的 rate_limit_event 讀出 5 小時 / 每週額度。
    /// 不讀任何登入憑證，只是代替使用者用了一次 Claude Code。
    /// </summary>
    public static class ClaudePoller
    {
        public static bool Running { get; private set; }
        public static string LastResult { get; private set; } = "";
        public static DateTime LastAttempt { get; private set; } = DateTime.MinValue;

        public static string FindClaude()
        {
            var local = Path.Combine(AppPaths.Home, ".local", "bin", "claude.exe");
            if (File.Exists(local)) return local;
            foreach (var dir in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(';'))
            {
                try
                {
                    var p = Path.Combine(dir.Trim(), "claude.exe");
                    if (File.Exists(p)) return p;
                }
                catch { }
            }
            return null;
        }

        /// <summary>執行一次。成功回傳 true，並已寫入 limits-claude.json。</summary>
        public static async Task<bool> PingAsync()
        {
            if (Running) return false;
            Running = true;
            LastAttempt = DateTime.Now;
            try
            {
                var exe = FindClaude();
                if (exe == null) { LastResult = "找不到 Claude Code"; return false; }

                var work = Path.Combine(Path.GetTempPath(), "usagebuddy-ping");
                Directory.CreateDirectory(work);

                var psi = new ProcessStartInfo(exe)
                {
                    WorkingDirectory = work,
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    StandardOutputEncoding = Encoding.UTF8,
                    StandardErrorEncoding = Encoding.UTF8
                };
                foreach (var a in new[] { "-p", "Reply with just: OK", "--model", "haiku", "--output-format", "stream-json", "--verbose" })
                    psi.ArgumentList.Add(a);

                using var proc = Process.Start(psi);
                var outTask = proc.StandardOutput.ReadToEndAsync();
                var errTask = proc.StandardError.ReadToEndAsync();
                var done = await Task.Run(() => proc.WaitForExit(90_000));
                if (!done) { try { proc.Kill(true); } catch { } LastResult = "Claude Code 超過 90 秒沒回應"; return false; }

                var output = await outTask;
                var err = await errTask;
                var (five, week) = Parse(output);
                if (five == null && week == null)
                {
                    var hint = (output + err).IndexOf("login", StringComparison.OrdinalIgnoreCase) >= 0 ? "（可能需要重新登入 Claude Code）" : "";
                    LastResult = "沒有拿到額度資料" + hint;
                    return false;
                }

                StatusLine.Save(five, week);
                LastResult = "OK";
                return true;
            }
            catch (Exception ex)
            {
                LastResult = "執行失敗：" + ex.Message;
                ErrorLog.Write("Claude 自動更新", ex);
                return false;
            }
            finally
            {
                Running = false;
                if (LastResult != "OK") ErrorLog.Write("Claude 自動更新失敗：" + LastResult);
                try
                {
                    File.WriteAllText(Path.Combine(AppPaths.DataDir, "claude-ping-last.txt"),
                        DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + LastResult + "\n");
                }
                catch { }
            }
        }

        /// <summary>從 stream-json 輸出找 rate_limit_event。</summary>
        static (LimitWindow five, LimitWindow week) Parse(string output)
        {
            LimitWindow five = null, week = null;
            foreach (var raw in output.Split('\n'))
            {
                var line = raw.Trim();
                if (!line.Contains("rate_limit")) continue;
                try
                {
                    using var doc = JsonDocument.Parse(line);
                    var o = doc.RootElement;
                    if (!JsonUtil.TryGet(o, "rate_limit_info", out var info)) continue;

                    if (JsonUtil.TryGet(info, "unifiedWindows", out var wins))
                    {
                        five = Win(wins, "five_hour") ?? five;
                        week = Win(wins, "seven_day") ?? week;
                    }
                    else
                    {
                        // 舊格式：只有一個視窗
                        var type = JsonUtil.Str(info, "rateLimitType");
                        var u = JsonUtil.Num(info, "utilization");
                        if (u != null)
                        {
                            var w = new LimitWindow { Used = u.Value * 100, ResetsAt = JsonUtil.Epoch(info, "resetsAt") };
                            if (type == "five_hour") five = w;
                            else if (type == "seven_day") week = w;
                        }
                    }
                }
                catch { }
            }
            return (five, week);
        }

        static LimitWindow Win(JsonElement wins, string key)
        {
            if (!JsonUtil.TryGet(wins, key, out var w)) return null;
            var u = JsonUtil.Num(w, "utilization");
            if (u == null) return null;
            // utilization 是 0～1 的比例
            return new LimitWindow { Used = u.Value * 100, ResetsAt = JsonUtil.Epoch(w, "resetsAt") };
        }
    }
}
