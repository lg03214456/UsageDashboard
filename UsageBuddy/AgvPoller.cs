using System;
using System.IO;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace UsageBuddy
{
    /// <summary>
    /// 在背景取得最新的 AGV 額度：
    /// 用 Windows 的虛擬終端機，在看不見的地方打開 agy 的「互動模式」。
    /// agy 啟動、登入完成時就會呼叫狀態列（UsageBuddy.exe --agv-statusline），把額度交給小額。
    /// 拿到額度就立刻關掉 agy。一般情況下不用問 agy 任何問題，所以不花額度；
    /// 如果 25 秒內狀態列都沒動，才會問一句「OK」讓 agy 動起來（這時會用掉一點點額度）。
    /// （agy -p 背景模式不會呼叫狀態列，實測拿不到額度，所以改用這個方法。）
    /// </summary>
    public static class AgvPoller
    {
        public static bool Running { get; private set; }
        public static DateTime LastAttempt { get; private set; } = DateTime.MinValue;
        public static string LastResult { get; private set; } = "";

        static string LimitsFile => Path.Combine(AppPaths.DataDir, "limits-agv.json");
        static DateTime FileTime() => File.Exists(LimitsFile) ? File.GetLastWriteTimeUtc(LimitsFile) : DateTime.MinValue;

        public static async Task<bool> PingAsync()
        {
            if (Running) return false;
            Running = true;
            LastAttempt = DateTime.Now;
            string screen = "";
            string diag = "";
            try
            {
                var exe = CliTools.FindAgy();
                if (exe == null) { LastResult = "找不到 Antigravity CLI（agy）"; return false; }
                if (!AgySetup.IsConfigured()) { LastResult = "還沒設定 agy 狀態列（設定 →「設定 agy 狀態列」）"; return false; }

                // 固定的工作資料夾（空的），agy 只會在這裡面活動
                var work = Path.Combine(AppPaths.DataDir, "agy-work");
                Directory.CreateDirectory(work);
                bool isCmd = exe.EndsWith(".cmd", StringComparison.OrdinalIgnoreCase);
                string cmdLine = isCmd ? "cmd.exe /c \"" + exe + "\"" : "\"" + exe + "\"";

                DateTime before = FileTime();
                var result = await Task.Run(async () =>
                {
                    using var pc = PseudoConsole.Start(cmdLine, work);
                    var start = DateTime.Now;
                    bool answeredTrust = false, askedOk = false;
                    DateTime? loginSeen = null;
                    try
                    {
                        while ((DateTime.Now - start).TotalSeconds < 75)
                        {
                            await Task.Delay(500);
                            if (FileTime() > before) return "OK";
                            if (pc.HasExited) return "agy 自己結束了";

                            string text = Clean(pc.Output);
                            // 還沒登入：不要替使用者選登入方式。
                            // agy 剛啟動時常常會先短暫顯示「尚未登入」，過幾秒就自動登入好，所以要連續 15 秒都停在登入畫面才放棄
                            string tail = text.Length > 1500 ? text.Substring(text.Length - 1500) : text;
                            if (Regex.IsMatch(tail, @"Select login method|Google OAuth", RegexOptions.IgnoreCase))
                            {
                                loginSeen ??= DateTime.Now;
                                if ((DateTime.Now - loginSeen.Value).TotalSeconds > 15)
                                    return "agy 需要登入：請在 PowerShell 輸入 agy 登入一次";
                                continue;
                            }
                            loginSeen = null;
                            // 第一次在這個資料夾開 agy，可能會問要不要信任這個資料夾（空的暫存資料夾，按 Enter 同意）
                            if (!answeredTrust && Regex.IsMatch(text, @"trust", RegexOptions.IgnoreCase))
                            {
                                answeredTrust = true;
                                pc.Send("\r");
                                continue;
                            }
                            // 25 秒都沒動靜：問一句讓 agy 動起來
                            if (!askedOk && (DateTime.Now - start).TotalSeconds > 25)
                            {
                                askedOk = true;
                                pc.Send("Reply with just: OK\r");
                            }
                        }
                        return "75 秒內 agy 都沒有回報額度";
                    }
                    finally
                    {
                        screen = Clean(pc.Output);
                        pc.Send("/quit\r");
                        await Task.Delay(800);
                    }
                });

                await Task.Delay(300);
                if (result == "OK" || FileTime() > before) { LastResult = "OK"; return true; }
                LastResult = result;
                return false;
            }
            catch (Exception ex)
            {
                LastResult = "執行失敗：" + ex.Message;
                diag = ex.ToString();
                ErrorLog.Write("AGV 自動更新", ex);
                return false;
            }
            finally
            {
                Running = false;
                if (LastResult != "OK") ErrorLog.Write("AGV 自動更新失敗：" + LastResult);
                try
                {
                    File.WriteAllText(Path.Combine(AppPaths.DataDir, "agv-ping-last.txt"),
                        DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + LastResult + "\n" + diag + "\n");
                    // 失敗時把 agy 的畫面文字存起來給 Claude 檢查（遮蔽 email，只留最後 6000 字）
                    if (LastResult != "OK" && screen.Length > 0)
                    {
                        var safe = Regex.Replace(screen, @"[A-Za-z0-9._%+-]+@[A-Za-z0-9.-]+\.[A-Za-z]{2,}", "(email 已遮蔽)");
                        if (safe.Length > 6000) safe = safe.Substring(safe.Length - 6000);
                        File.WriteAllText(Path.Combine(AppPaths.DataDir, "agv-ping-output.txt"), safe);
                    }
                }
                catch { }
            }
        }

        /// <summary>去掉終端機的顏色、游標控制碼，只留文字。</summary>
        static string Clean(string s)
        {
            s = Regex.Replace(s, @"\x1B\][^\x07\x1B]*(\x07|\x1B\\)", "");
            s = Regex.Replace(s, @"\x1B\[[0-9;?]*[ -/]*[@-~]", "");
            s = Regex.Replace(s, @"\x1B[@-_]", "");
            return s;
        }
    }
}
