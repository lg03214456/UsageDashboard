using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading;

namespace UsageBuddy
{
    public static class Program
    {
        [STAThread]
        public static int Main(string[] args)
        {
            // 數字一律用「.」當小數點，避免在其他語系的 Windows 上畫圖出錯
            System.Globalization.CultureInfo.DefaultThreadCurrentCulture = System.Globalization.CultureInfo.InvariantCulture;
            System.Globalization.CultureInfo.CurrentCulture = System.Globalization.CultureInfo.InvariantCulture;

            // Claude Code 狀態列模式：Claude Code 每次會把 JSON 從 stdin 傳進來
            if (args.Any(a => a.Equals("--statusline", StringComparison.OrdinalIgnoreCase)))
                return StatusLine.Run();

            // Antigravity CLI（agy）狀態列模式：agy 每次會把 JSON 從 stdin 傳進來
            if (args.Any(a => a.Equals("--agv-statusline", StringComparison.OrdinalIgnoreCase)))
                return AntigravityReader.RunStatusLine();

            // 只允許開一個小人物
            using var mutex = new Mutex(true, "UsageBuddy_SingleInstance", out bool isNew);
            if (!isNew) return 0;

            // 錯誤紀錄：任何沒處理到的錯誤都寫進 %APPDATA%\UsageBuddy\error.log
            AppDomain.CurrentDomain.UnhandledException += (s, e) =>
                ErrorLog.Write("程式意外結束", e.ExceptionObject as Exception ?? new Exception(e.ExceptionObject?.ToString()));
            System.Threading.Tasks.TaskScheduler.UnobservedTaskException += (s, e) =>
            {
                ErrorLog.Write("背景工作錯誤", e.Exception);
                e.SetObserved();
            };

            var app = new System.Windows.Application { ShutdownMode = System.Windows.ShutdownMode.OnExplicitShutdown };
            app.DispatcherUnhandledException += (s, e) =>
            {
                ErrorLog.Write("畫面錯誤（已略過，程式繼續執行）", e.Exception);
                e.Handled = true;
            };
            ErrorLog.Write("啟動");
            var win = new MainWindow();
            app.Run(win);
            return 0;
        }
    }

    /// <summary>
    /// 被 Claude Code 當成狀態列指令呼叫：
    /// 1) 把 rate_limits 存到 %APPDATA%\UsageBuddy\limits-claude.json
    /// 2) 在 Claude Code 底部印出「5h 剩 77% · 週 剩 59%」
    /// </summary>
    public static class StatusLine
    {
        public static int Run()
        {
            string input;
            try
            {
                using var reader = new StreamReader(Console.OpenStandardInput(), new UTF8Encoding(false));
                input = reader.ReadToEnd();
            }
            catch { input = ""; }

            var parts = new System.Collections.Generic.List<string>();
            string note = "沒有 rate_limits 欄位（可能還沒送出訊息，或不是 Pro/Max 訂閱）";
            try
            {
                using var doc = JsonDocument.Parse(string.IsNullOrWhiteSpace(input) ? "{}" : input);
                var root = doc.RootElement;

                if (JsonUtil.TryGet(root, "model", out var model))
                {
                    var name = JsonUtil.Str(model, "display_name");
                    if (!string.IsNullOrEmpty(name)) parts.Add(name);
                }

                if (JsonUtil.TryGet(root, "rate_limits", out var rl))
                {
                    JsonUtil.TryGet(rl, "five_hour", out var five);
                    JsonUtil.TryGet(rl, "seven_day", out var week);
                    var f = ToWindow(five);
                    var w = ToWindow(week);
                    note = "有 rate_limits 欄位，但沒有 5 小時 / 每週資料";
                    if (f != null || w != null)
                    {
                        note = "OK 已收到額度：5h " + (f != null ? Math.Round(f.Remaining) + "%" : "-") + "，Week " + (w != null ? Math.Round(w.Remaining) + "%" : "-");
                        Save(f, w);
                        if (f != null) parts.Add("5h 剩 " + Math.Round(f.Remaining) + "%");
                        if (w != null) parts.Add("Week 剩 " + Math.Round(w.Remaining) + "%");
                    }
                }
            }
            catch (Exception ex) { note = "讀取失敗：" + ex.Message; ErrorLog.Write("狀態列模式", ex); }

            // 診斷紀錄：只保留最近一次，方便確認 Claude Code 有沒有呼叫到這裡
            try
            {
                File.WriteAllText(Path.Combine(AppPaths.DataDir, "statusline-last.txt"),
                    DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  Claude Code 有呼叫小額\n" + note + "\n");
            }
            catch { }

            try
            {
                var bytes = new UTF8Encoding(false).GetBytes(string.Join(" · ", parts));
                using var stdout = Console.OpenStandardOutput();
                stdout.Write(bytes, 0, bytes.Length);
            }
            catch { }
            return 0;
        }

        static LimitWindow ToWindow(JsonElement e)
        {
            if (e.ValueKind != JsonValueKind.Object) return null;
            var used = JsonUtil.Num(e, "used_percentage") ?? JsonUtil.Num(e, "utilization");
            if (used == null) return null;
            return new LimitWindow { Used = used.Value, ResetsAt = JsonUtil.Epoch(e, "resets_at") };
        }

        public static void Save(LimitWindow five, LimitWindow week)
        {
            // 只拿到其中一個視窗時，保留上一次的另一個
            var prev = LimitsReader.ReadClaude();
            var obj = new
            {
                captured_at = DateTimeOffset.UtcNow.ToUnixTimeSeconds(),
                five_hour = Pack(five ?? prev?.FiveHour),
                seven_day = Pack(week ?? prev?.Week)
            };
            var tmp = AppPaths.ClaudeLimitsFile + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(obj));
            File.Move(tmp, AppPaths.ClaudeLimitsFile, true);
        }

        static object Pack(LimitWindow w) => w == null ? null : new { used = w.Used, resets_at = w.ResetsAt };
    }
}
