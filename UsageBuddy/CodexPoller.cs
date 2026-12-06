using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading.Tasks;

namespace UsageBuddy
{
    /// <summary>
    /// 在背景叫 Codex CLI 回答一句「OK」，讓 Codex 把最新額度寫進 ~/.codex/sessions，
    /// 小額再照平常的方式讀取。用來抓「網頁、手機、別台電腦」用掉的 ChatGPT/Codex 額度。
    /// 每次會用掉一點點 ChatGPT/Codex 額度，所以預設關閉。
    /// </summary>
    public static class CodexPoller
    {
        public static bool Running { get; private set; }
        public static DateTime LastAttempt { get; private set; } = DateTime.MinValue;
        public static string LastResult { get; private set; } = "";

        public static async Task<bool> PingAsync()
        {
            if (Running) return false;
            Running = true;
            LastAttempt = DateTime.Now;
            try
            {
                var exe = CliTools.FindCodex();
                if (exe == null) { LastResult = "找不到 Codex CLI"; return false; }
                long before = LimitsReader.ReadCodex()?.CapturedAt ?? 0;

                var work = Path.Combine(Path.GetTempPath(), "usagebuddy-ping");
                Directory.CreateDirectory(work);

                // npm 裝的是 codex.cmd，要透過 cmd 執行
                bool isCmd = exe.EndsWith(".cmd", StringComparison.OrdinalIgnoreCase) || exe.EndsWith(".bat", StringComparison.OrdinalIgnoreCase);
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
                foreach (var a in new[] { "exec", "--skip-git-repo-check", "Reply with just: OK" })
                    psi.ArgumentList.Add(a);

                using var proc = Process.Start(psi);
                try { proc.StandardInput.Close(); } catch { }
                var outTask = proc.StandardOutput.ReadToEndAsync();
                var errTask = proc.StandardError.ReadToEndAsync();
                var done = await Task.Run(() => proc.WaitForExit(120_000));
                if (!done) { try { proc.Kill(true); } catch { } LastResult = "Codex CLI 超過 120 秒沒回應"; return false; }
                var all = (await outTask) + (await errTask);

                // Codex 寫完紀錄檔可能晚一點點
                for (int i = 0; i < 10; i++)
                {
                    long after = LimitsReader.ReadCodex()?.CapturedAt ?? 0;
                    if (after > before) { LastResult = "OK"; return true; }
                    await Task.Delay(500);
                }
                LastResult = "沒有拿到新的額度資料"
                             + (all.IndexOf("login", StringComparison.OrdinalIgnoreCase) >= 0 ? "（可能需要在 PowerShell 輸入 codex 重新登入）" : "");
                return false;
            }
            catch (Exception ex)
            {
                LastResult = "執行失敗：" + ex.Message;
                ErrorLog.Write("ChatGPT/Codex 自動更新", ex);
                return false;
            }
            finally
            {
                Running = false;
                if (LastResult != "OK") ErrorLog.Write("ChatGPT/Codex 自動更新失敗：" + LastResult);
                try
                {
                    File.WriteAllText(Path.Combine(AppPaths.DataDir, "codex-ping-last.txt"),
                        DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + LastResult + "\n");
                }
                catch { }
            }
        }
    }
}
