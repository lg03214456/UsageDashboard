using System;
using System.IO;
using System.Text.Json;

namespace UsageBuddy
{
    /// <summary>一個額度視窗（5 小時或每週）。</summary>
    public class LimitWindow
    {
        public double Used;          // 已用 %（0–100）
        public long? ResetsAt;       // 重置時間（Unix 秒）

        public bool IsReset => ResetsAt.HasValue && ResetsAt.Value < DateTimeOffset.UtcNow.ToUnixTimeSeconds();

        /// <summary>剩餘 %。已過重置時間就視為 100%。</summary>
        public double Remaining => IsReset ? 100 : Math.Max(0, Math.Min(100, 100 - Used));
    }

    /// <summary>某個服務（Claude 或 Codex）的額度快照。</summary>
    public class ProviderLimits
    {
        public LimitWindow FiveHour;
        public LimitWindow Week;
        public long CapturedAt;      // 資料時間（Unix 秒）
    }

    public static class AppPaths
    {
        public static string DataDir
        {
            get
            {
                var d = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "UsageBuddy");
                Directory.CreateDirectory(d);
                return d;
            }
        }

        public static string ClaudeLimitsFile => Path.Combine(DataDir, "limits-claude.json");
        public static string SettingsFile => Path.Combine(DataDir, "settings.json");
        public static string Home => Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

        public static string CodexHome
        {
            get
            {
                var env = Environment.GetEnvironmentVariable("CODEX_HOME");
                return string.IsNullOrWhiteSpace(env) ? Path.Combine(Home, ".codex") : env;
            }
        }

        public static string ClaudeHome
        {
            get
            {
                var env = Environment.GetEnvironmentVariable("CLAUDE_CONFIG_DIR");
                return string.IsNullOrWhiteSpace(env) ? Path.Combine(Home, ".claude") : env;
            }
        }
    }

    public class AppSettings
    {
        public bool Pinned { get; set; } = false;
        public double? Left { get; set; }
        public double? Top { get; set; }
        public bool Notify { get; set; } = true;
        public bool LongHair { get; set; } = true;
        public bool Walk { get; set; } = true;
        public bool FirstRunDone { get; set; } = false;
        public int QuietStart { get; set; } = 1;    // 夜間暫停自動更新：開始（點），-1 = 關閉
        public int QuietEnd { get; set; } = 7;      // 夜間暫停自動更新：結束（點）
        public bool Chatter { get; set; } = true;   // 閒聊與整點報時
        public int ClaudeAutoMinutes { get; set; } = 30;   // 30 = 每半小時；0 = 只手動
        public int CodexAutoMin { get; set; } = 30;   // ChatGPT/Codex 背景更新：30 = 每半小時（預設）；0 = 只手動
        public int AgvAutoMin { get; set; } = 30;     // AGV（agy）背景更新：30 = 每半小時（預設）；0 = 只手動
        public int Size { get; set; } = 1;
        public bool HideFullscreen { get; set; } = true;   // 全螢幕（遊戲、影片、簡報）時自動躲起來
        public bool UpdateCheck { get; set; } = true;      // 自動檢查新版本（只連 GitHub）
        public string UpdateNotified { get; set; }          // 已經通知過的新版本，避免重複提醒          // 人物大小：0 小、1 中（預設）、2 大

        public static AppSettings Load()
        {
            try
            {
                if (File.Exists(AppPaths.SettingsFile))
                    return JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(AppPaths.SettingsFile)) ?? new AppSettings();
            }
            catch { }
            return new AppSettings();
        }

        public void Save()
        {
            try
            {
                File.WriteAllText(AppPaths.SettingsFile,
                    JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
            }
            catch { }
        }
    }

    public static class JsonUtil
    {
        public static bool TryGet(JsonElement e, string name, out JsonElement value)
        {
            value = default;
            if (e.ValueKind != JsonValueKind.Object) return false;
            if (!e.TryGetProperty(name, out value)) return false;
            return value.ValueKind != JsonValueKind.Null && value.ValueKind != JsonValueKind.Undefined;
        }

        public static double? Num(JsonElement e, string name)
        {
            if (!TryGet(e, name, out var v)) return null;
            if (v.ValueKind == JsonValueKind.Number) return v.GetDouble();
            if (v.ValueKind == JsonValueKind.String && double.TryParse(v.GetString(), System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out var d)) return d;
            return null;
        }

        /// <summary>把數字（秒或毫秒）或 ISO 時間字串轉成 Unix 秒。</summary>
        public static long? Epoch(JsonElement e, string name)
        {
            if (!TryGet(e, name, out var v)) return null;
            if (v.ValueKind == JsonValueKind.Number)
            {
                var n = v.GetDouble();
                return (long)(n > 1e12 ? n / 1000 : n);
            }
            if (v.ValueKind == JsonValueKind.String)
            {
                var s = v.GetString();
                if (double.TryParse(s, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var n))
                    return (long)(n > 1e12 ? n / 1000 : n);
                if (DateTimeOffset.TryParse(s, System.Globalization.CultureInfo.InvariantCulture,
                        System.Globalization.DateTimeStyles.AssumeUniversal, out var dto))
                    return dto.ToUnixTimeSeconds();
            }
            return null;
        }

        public static string Str(JsonElement e, string name)
        {
            if (!TryGet(e, name, out var v)) return null;
            return v.ValueKind == JsonValueKind.String ? v.GetString() : v.ToString();
        }
    }
}
