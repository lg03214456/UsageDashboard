using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;

namespace UsageBuddy
{
    /// <summary>
    /// 在背景用 agy 的官方 headless 模式（agy -p）問一句「OK」，拿到最新的 AGV 額度。
    /// 拿額度的方式（依序嘗試）：
    ///   1) agy 執行時有呼叫狀態列 → limits-agv.json 會被更新
    ///   2) agy 的 JSON 輸出裡有 quota 欄位 → 直接存下來
    /// 每次會用掉一點點 AGV 額度。這個做法還在實測，結果記在 agv-ping-last.txt。
    /// </summary>
    public static class AgvPoller
    {
        public static bool Running { get; private set; }
        public static DateTime LastAttempt { get; private set; } = DateTime.MinValue;
        public static string LastResult { get; private set; } = "";

        static string LimitsFile => Path.Combine(AppPaths.DataDir, "limits-agv.json");

        public static async Task<bool> PingAsync()
        {
            if (Running) return false;
            Running = true;
            LastAttempt = DateTime.Now;
            string diag = "";
            try
            {
                var exe = CliTools.FindAgy();
                if (exe == null) { LastResult = "找不到 Antigravity CLI（agy）"; return false; }
                DateTime before = File.Exists(LimitsFile) ? File.GetLastWriteTimeUtc(LimitsFile) : DateTime.MinValue;

                var work = Path.Combine(Path.GetTempPath(), "usagebuddy-ping");
                Directory.CreateDirectory(work);
                bool isCmd = exe.EndsWith(".cmd", StringComparison.OrdinalIgnoreCase);
                var psi = new ProcessStartInfo(isCmd ? "cmd.exe" : exe)
                {
                    WorkingDirectory = work,
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    RedirectStandardInput = true,
                    StandardOutputEncoding = Encoding.UTF8,
                    StandardErrorEncoding = Encoding.UTF8
                };
                if (isCmd) { psi.ArgumentList.Add("/c"); psi.ArgumentList.Add(exe); }
                foreach (var a in new[] { "-p", "Reply with just: OK", "--output-format", "stream-json", "--print-timeout", "90s" })
                    psi.ArgumentList.Add(a);

                using var proc = Process.Start(psi);
                try { proc.StandardInput.Close(); } catch { }
                var outTask = proc.StandardOutput.ReadToEndAsync();
                var errTask = proc.StandardError.ReadToEndAsync();
                // 已知問題：agy -p 在沒有終端機時可能卡住，所以最多等 120 秒就結束它
                var done = await Task.Run(() => proc.WaitForExit(120_000));
                if (!done) { try { proc.Kill(true); } catch { } }
                string output = done ? await outTask : "";
                string err = done ? await errTask : "";
                diag = "結束代碼：" + (done ? proc.ExitCode.ToString() : "逾時") + "；輸出 " + output.Length + " 字";

                // 1) 狀態列有被呼叫
                await Task.Delay(800);
                DateTime after = File.Exists(LimitsFile) ? File.GetLastWriteTimeUtc(LimitsFile) : DateTime.MinValue;
                if (after > before) { LastResult = "OK（agy 狀態列）"; return true; }

                // 2) JSON 輸出裡有 quota
                if (TrySaveQuotaFromOutput(output)) { LastResult = "OK（agy 輸出）"; return true; }

                LastResult = !done ? "agy 超過 120 秒沒回應"
                           : (output + err).IndexOf("auth", StringComparison.OrdinalIgnoreCase) >= 0 ? "沒有拿到額度（可能需要在 PowerShell 輸入 agy 重新登入）"
                           : "agy 有執行，但沒有回報額度";
                return false;
            }
            catch (Exception ex)
            {
                LastResult = "執行失敗：" + ex.Message;
                ErrorLog.Write("AGV 自動更新", ex);
                return false;
            }
            finally
            {
                Running = false;
                if (!LastResult.StartsWith("OK")) ErrorLog.Write("AGV 自動更新失敗：" + LastResult);
                try
                {
                    File.WriteAllText(Path.Combine(AppPaths.DataDir, "agv-ping-last.txt"),
                        DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + LastResult + "\n" + diag + "\n");
                }
                catch { }
            }
        }

        /// <summary>在 agy 的 stream-json 輸出裡找 "quota" 物件，有的話存成 limits-agv.json。</summary>
        static bool TrySaveQuotaFromOutput(string output)
        {
            if (string.IsNullOrEmpty(output) || output.IndexOf("\"quota\"", StringComparison.Ordinal) < 0) return false;
            foreach (var raw in output.Split('\n'))
            {
                var line = raw.Trim();
                if (!line.StartsWith("{") || !line.Contains("\"quota\"")) continue;
                try
                {
                    using var doc = JsonDocument.Parse(line);
                    if (Find(doc.RootElement, out var quota))
                    {
                        long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
                        var json = "{\"captured_at\":" + now + ",\"quota\":" + quota.GetRawText() + "}";
                        var tmp = LimitsFile + ".tmp";
                        File.WriteAllText(tmp, json);
                        File.Move(tmp, LimitsFile, true);
                        return true;
                    }
                }
                catch { }
            }
            return false;
        }

        /// <summary>遞迴找第一個名稱是 quota、內容是物件且裡面有 remaining_fraction 的欄位。</summary>
        static bool Find(JsonElement e, out JsonElement quota)
        {
            quota = default;
            if (e.ValueKind == JsonValueKind.Object)
            {
                foreach (var p in e.EnumerateObject())
                {
                    if (p.Name == "quota" && p.Value.ValueKind == JsonValueKind.Object && p.Value.GetRawText().Contains("remaining_"))
                    { quota = p.Value; return true; }
                    if (Find(p.Value, out quota)) return true;
                }
            }
            else if (e.ValueKind == JsonValueKind.Array)
            {
                foreach (var x in e.EnumerateArray()) if (Find(x, out quota)) return true;
            }
            return false;
        }
    }
}
