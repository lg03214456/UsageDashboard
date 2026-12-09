using System;
using System.Net.Http;
using System.Text.Json;
using System.Threading.Tasks;

namespace UsageBuddy
{
    /// <summary>
    /// 新版本通知：查 GitHub Releases 上最新的版本，比現在的新就通知。
    /// 只連 GitHub 的公開 API，不送出任何個人資料；設定裡可以關掉。
    /// </summary>
    public static class UpdateChecker
    {
        /// <summary>發佈新版本的 GitHub 倉庫（公開）。</summary>
        public const string Repo = "lg03214456/UsageDashboard";

        public static string LatestTag { get; private set; }
        public static string LatestUrl { get; private set; }
        public static DateTime LastCheck { get; private set; } = DateTime.MinValue;

        /// <summary>現在執行的版本，例如 1.4.0。</summary>
        public static Version Current =>
            typeof(UpdateChecker).Assembly.GetName().Version ?? new Version(0, 0, 0);

        /// <summary>GitHub 上有比較新的版本嗎？（要先 CheckAsync）</summary>
        public static bool HasNewer => Parse(LatestTag) is Version v && v > Trim(Current);

        public static async Task<bool> CheckAsync()
        {
            LastCheck = DateTime.Now;
            try
            {
                using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
                http.DefaultRequestHeaders.UserAgent.ParseAdd("UsageBuddy/" + Trim(Current));
                http.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
                var json = await http.GetStringAsync("https://api.github.com/repos/" + Repo + "/releases/latest");
                using var doc = JsonDocument.Parse(json);
                var root = doc.RootElement;
                if (root.TryGetProperty("draft", out var d) && d.ValueKind == JsonValueKind.True) return false;
                LatestTag = root.TryGetProperty("tag_name", out var t) ? t.GetString() : null;
                LatestUrl = root.TryGetProperty("html_url", out var u) ? u.GetString() : "https://github.com/" + Repo + "/releases/latest";
                return HasNewer;
            }
            catch (Exception ex)
            {
                // 沒網路或 GitHub 暫時連不上都很正常，只記一行，不打擾使用者
                ErrorLog.Write("檢查新版本失敗：" + ex.Message);
                return false;
            }
        }

        static Version Parse(string tag)
        {
            if (string.IsNullOrEmpty(tag)) return null;
            var s = tag.Trim().TrimStart('v', 'V');
            int dash = s.IndexOfAny(new[] { '-', '+' });
            if (dash >= 0) s = s.Substring(0, dash);   // v1.5.0-beta 之類的先不算
            return Version.TryParse(s, out var v) ? Trim(v) : null;
        }

        /// <summary>只比主版本.次版本.修訂版三位。</summary>
        static Version Trim(Version v) => new Version(v.Major, Math.Max(0, v.Minor), Math.Max(0, v.Build));
    }
}
