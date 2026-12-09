using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;

namespace UsageBuddy
{
    /// <summary>
    /// 使用報表：產生一個單一的 HTML 檔（圖表都是內嵌 SVG，不需要網路），用瀏覽器打開，可以列印成 PDF。
    /// 內容只有用量數字和日期，不含帳號、email、路徑或對話內容。
    /// 存到「文件\額度小幫手報表\」。
    /// </summary>
    public static class ReportBuilder
    {
        static readonly CultureInfo Tw = new CultureInfo("zh-TW");

        record Pool(string Id, string Name, string Color);

        static readonly Pool[] Pools =
        {
            new Pool("claude", "Claude", "#D97757"),
            new Pool("codex", "ChatGPT/Codex", "#10A37F"),
            new Pool("ag-gemini", "AGV Gemini", "#4C8DF6"),
            new Pool("ag-claude", "AGV Claude/GPT", "#A78BFA"),
            new Pool("ag-argon", "AGV Argon", "#F2994A"),
        };

        public static string Folder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "額度小幫手報表");

        /// <summary>產生最近 days 天的報表並用預設瀏覽器打開。回傳檔案路徑。</summary>
        public static string BuildAndOpen(int days)
        {
            var html = Build(days);
            Directory.CreateDirectory(Folder);
            var path = Path.Combine(Folder, "使用報表_" + days + "天_" + DateTime.Now.ToString("yyyyMMdd_HHmm") + ".html");
            File.WriteAllText(path, html, new UTF8Encoding(true));
            Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
            return path;
        }

        static string E(string s) => WebUtility.HtmlEncode(s);
        static string N(double v) => v.ToString("0.##", CultureInfo.InvariantCulture);

        public static string Build(int days)
        {
            var tokens = UsageStats.Load(days);
            var from = DateTime.Today.AddDays(-(days - 1));
            long since = new DateTimeOffset(from).ToUnixTimeSeconds();
            long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();

            var sb = new StringBuilder();
            sb.Append(@"<!DOCTYPE html><html lang=""zh-Hant""><head><meta charset=""utf-8"">
<meta name=""viewport"" content=""width=device-width,initial-scale=1"">
<title>額度小幫手使用報表</title><style>
:root{--ink:#1d2330;--sub:#5b6474;--line:#e3e7ee;--bg:#f6f7fb}
*{box-sizing:border-box}body{margin:0;background:var(--bg);color:var(--ink);font-family:""Microsoft JhengHei UI"",""Segoe UI"",sans-serif;font-size:14px;line-height:1.55}
.wrap{max-width:980px;margin:0 auto;padding:32px 28px 48px}
h1{font-size:26px;margin:0 0 4px}h2{font-size:18px;margin:34px 0 12px;padding-bottom:6px;border-bottom:2px solid var(--line)}
.meta{color:var(--sub);font-size:13px}
.cards{display:grid;grid-template-columns:repeat(auto-fit,minmax(200px,1fr));gap:12px;margin-top:16px}
.card{background:#fff;border:1px solid var(--line);border-radius:12px;padding:14px 16px}
.card .k{color:var(--sub);font-size:12.5px;display:flex;align-items:center;gap:6px}
.card .v{font-size:24px;font-weight:700;margin-top:2px}.card .s{color:var(--sub);font-size:12px;margin-top:2px}
.dot{width:9px;height:9px;border-radius:50%;display:inline-block}
.panel{background:#fff;border:1px solid var(--line);border-radius:12px;padding:16px 18px;margin-top:12px}
.legend{display:flex;gap:16px;flex-wrap:wrap;color:var(--sub);font-size:12.5px;margin-bottom:8px}
.legend span{display:flex;align-items:center;gap:6px}
table{width:100%;border-collapse:collapse;font-size:13px}th,td{padding:7px 8px;border-bottom:1px solid var(--line);text-align:right}
th:first-child,td:first-child{text-align:left}th{color:var(--sub);font-weight:600;background:#fafbfd}
.q{display:grid;grid-template-columns:repeat(auto-fit,minmax(280px,1fr));gap:12px}
.q h3{margin:0 0 4px;font-size:15px;display:flex;align-items:center;gap:7px}
.stat{color:var(--sub);font-size:12.5px}
.note{color:var(--sub);font-size:12px;margin-top:28px}
svg text{font-family:inherit}
@media print{body{background:#fff}.panel,.card{break-inside:avoid}}
</style></head><body><div class=""wrap"">");

            sb.Append("<h1>額度小幫手使用報表</h1>");
            sb.Append("<div class=\"meta\">期間：").Append(from.ToString("yyyy/MM/dd")).Append(" ～ ").Append(DateTime.Today.ToString("yyyy/MM/dd"))
              .Append("（").Append(days).Append(" 天）　產生時間：").Append(DateTime.Now.ToString("yyyy/MM/dd HH:mm")).Append("</div>");

            // ---------- 摘要 ----------
            var tokenPools = new[]
            {
                (name: "Claude Code", color: "#D97757", get: (Func<UsageStats.Day, long>)(d => d.Claude)),
                (name: "Codex", color: "#10A37F", get: (Func<UsageStats.Day, long>)(d => d.Codex)),
                (name: "AGV（agy）", color: "#4C8DF6", get: (Func<UsageStats.Day, long>)(d => d.Agv)),
            };
            sb.Append("<h2>摘要</h2><div class=\"cards\">");
            long grand = tokens.Sum(d => d.Claude + d.Codex + d.Agv);
            var peak = tokens.OrderByDescending(d => d.Claude + d.Codex + d.Agv).FirstOrDefault();
            sb.Append(Card("#1d2330", "三家合計 token", UsageStats.Fmt(grand),
                peak != null && grand > 0 ? "用最多的一天：" + peak.Date.ToString("MM/dd ddd", Tw) + "（" + UsageStats.Fmt(peak.Claude + peak.Codex + peak.Agv) + "）" : "這段期間沒有紀錄"));
            foreach (var p in tokenPools)
            {
                long sum = tokens.Sum(p.get);
                int active = tokens.Count(d => p.get(d) > 0);
                sb.Append(Card(p.color, p.name, UsageStats.Fmt(sum),
                    active > 0 ? "有用的天數 " + active + " 天，平均每天 " + UsageStats.Fmt(sum / Math.Max(1, active)) : "這段期間沒有紀錄"));
            }
            sb.Append("</div>");

            // ---------- 每日 token 圖 ----------
            sb.Append("<h2>每日 token 用量</h2><div class=\"panel\"><div class=\"legend\">");
            foreach (var p in tokenPools) sb.Append("<span><i class=\"dot\" style=\"background:").Append(p.color).Append("\"></i>").Append(E(p.name)).Append("</span>");
            sb.Append("</div>").Append(StackedBars(tokens, tokenPools.Select(p => (p.color, p.get)).ToArray())).Append("</div>");

            // ---------- 額度變化 ----------
            sb.Append("<h2>額度變化（已用 %）</h2><div class=\"q\">");
            bool anyQuota = false;
            foreach (var pool in Pools)
            {
                var pts = History.Load(pool.Id, since);
                if (pts.Count == 0) continue;
                anyQuota = true;
                var five = pts.Where(x => x.F >= 0).Select(x => (x.T, x.F)).ToList();
                var week = pts.Where(x => x.W >= 0).Select(x => (x.T, x.W)).ToList();
                sb.Append("<div class=\"panel\"><h3><i class=\"dot\" style=\"background:").Append(pool.Color).Append("\"></i>").Append(E(pool.Name)).Append("</h3>");
                sb.Append(LineChart(since, now, five, week, pool.Color));
                var stats = new List<string>();
                if (five.Count > 0)
                {
                    stats.Add("5h 最高用到 " + N(Math.Round(five.Max(x => x.Item2))) + "%");
                    int hot = CountEpisodes(pts.Where(x => x.F >= 0).ToList(), 80);
                    if (hot > 0) stats.Add("5h 用到 80% 以上 " + hot + " 次");
                }
                if (week.Count > 0) stats.Add("Week 最高用到 " + N(Math.Round(week.Max(x => x.Item2))) + "%");
                sb.Append("<div class=\"stat\">").Append(E(string.Join("　·　", stats))).Append("</div></div>");
            }
            if (!anyQuota) sb.Append("<div class=\"panel stat\">這段期間沒有額度紀錄。</div>");
            sb.Append("</div>");
            sb.Append("<div class=\"legend\" style=\"margin-top:8px\"><span>實線：5h 額度</span><span>虛線：Week 額度</span><span>只會顯示小額開著時記錄到的資料點</span></div>");

            // ---------- 明細表 ----------
            sb.Append("<h2>每日明細</h2><div class=\"panel\"><table><tr><th>日期</th>");
            foreach (var p in tokenPools) sb.Append("<th>").Append(E(p.name)).Append("</th>");
            sb.Append("<th>合計</th></tr>");
            foreach (var d in tokens.AsEnumerable().Reverse())
            {
                sb.Append("<tr><td>").Append(d.Date.ToString("MM/dd ddd", Tw)).Append("</td>");
                foreach (var p in tokenPools) sb.Append("<td>").Append(Num(p.get(d))).Append("</td>");
                sb.Append("<td><b>").Append(Num(d.Claude + d.Codex + d.Agv)).Append("</b></td></tr>");
            }
            sb.Append("</table></div>");

            sb.Append("<div class=\"note\">資料來源：本機的 Claude Code、Codex 紀錄，以及 agy 狀態列交給額度小幫手的資料。")
              .Append("網頁版、聊天 App、Antigravity 視窗版的 token 不會留在電腦上，所以不包含在每日 token 裡；額度 % 則是帳號共用的，包含所有使用。")
              .Append("<br>本報表只含用量數字與日期，不含帳號、email 或對話內容。由額度小幫手 v")
              .Append(E(ErrorLog.Version)).Append(" 產生。</div>");
            sb.Append("</div></body></html>");
            return sb.ToString();
        }

        static string Num(long v) => v == 0 ? "<span style=\"color:#b5bccb\">–</span>" : v.ToString("N0", CultureInfo.InvariantCulture);

        static string Card(string color, string label, string value, string sub) =>
            "<div class=\"card\"><div class=\"k\"><i class=\"dot\" style=\"background:" + color + "\"></i>" + E(label) +
            "</div><div class=\"v\">" + E(value) + "</div><div class=\"s\">" + E(sub) + "</div></div>";

        /// <summary>算「5h 已用超過 threshold%」發生了幾次（同一個重置週期只算一次）。</summary>
        static int CountEpisodes(List<History.Pt> pts, double threshold)
        {
            var seen = new HashSet<long>();
            foreach (var p in pts)
                if (p.F >= threshold) seen.Add(p.FR ?? p.T / 18000);
            return seen.Count;
        }

        /// <summary>每日 token 堆疊長條圖（SVG）。</summary>
        static string StackedBars(List<UsageStats.Day> days, (string color, Func<UsageStats.Day, long> get)[] series)
        {
            const int W = 900, H = 260, L = 56, R = 10, T = 10, B = 34;
            long max = Math.Max(1, days.Max(d => series.Sum(s => s.get(d))));
            double nice = NiceCeil(max);
            double cw = (W - L - R) / (double)days.Count;
            double bw = Math.Max(4, Math.Min(36, cw * 0.62));
            var sb = new StringBuilder();
            sb.Append("<svg viewBox=\"0 0 ").Append(W).Append(' ').Append(H).Append("\" width=\"100%\" role=\"img\" aria-label=\"每日 token 用量\">");
            for (int i = 0; i <= 4; i++)
            {
                double v = nice * i / 4, y = T + (H - T - B) * (1 - i / 4.0);
                sb.Append("<line x1=\"").Append(L).Append("\" x2=\"").Append(W - R).Append("\" y1=\"").Append(N(y)).Append("\" y2=\"").Append(N(y))
                  .Append("\" stroke=\"#e3e7ee\"/><text x=\"").Append(L - 8).Append("\" y=\"").Append(N(y + 4)).Append("\" font-size=\"11\" fill=\"#8a93a3\" text-anchor=\"end\">")
                  .Append(E(UsageStats.Fmt((long)v))).Append("</text>");
            }
            int every = days.Count <= 14 ? 1 : 3;
            for (int i = 0; i < days.Count; i++)
            {
                var d = days[i];
                double x = L + cw * i + (cw - bw) / 2, y = H - B;
                foreach (var s in series)
                {
                    long v = s.get(d);
                    if (v <= 0) continue;
                    double h = (H - T - B) * v / nice;
                    y -= h;
                    sb.Append("<rect x=\"").Append(N(x)).Append("\" y=\"").Append(N(y)).Append("\" width=\"").Append(N(bw)).Append("\" height=\"").Append(N(Math.Max(0.5, h)))
                      .Append("\" fill=\"").Append(s.color).Append("\" rx=\"2\"><title>").Append(d.Date.ToString("MM/dd")).Append("：").Append(v.ToString("N0", CultureInfo.InvariantCulture)).Append("</title></rect>");
                }
                if (i % every == 0 || i == days.Count - 1)
                    sb.Append("<text x=\"").Append(N(L + cw * i + cw / 2)).Append("\" y=\"").Append(H - 12).Append("\" font-size=\"11\" fill=\"#8a93a3\" text-anchor=\"middle\">")
                      .Append(d.Date.ToString("MM/dd")).Append("</text>");
            }
            sb.Append("</svg>");
            return sb.ToString();
        }

        /// <summary>額度已用 % 的折線圖：實線 5h、虛線 Week。</summary>
        static string LineChart(long from, long to, List<(long T, double V)> five, List<(long T, double V)> week, string color)
        {
            const int W = 440, H = 150, L = 34, R = 8, T = 8, B = 22;
            double X(long t) => L + (W - L - R) * Math.Max(0, Math.Min(1, (t - from) / (double)Math.Max(1, to - from)));
            double Y(double v) => T + (H - T - B) * (1 - Math.Max(0, Math.Min(100, v)) / 100.0);
            var sb = new StringBuilder();
            sb.Append("<svg viewBox=\"0 0 ").Append(W).Append(' ').Append(H).Append("\" width=\"100%\">");
            foreach (var v in new[] { 0, 50, 100 })
                sb.Append("<line x1=\"").Append(L).Append("\" x2=\"").Append(W - R).Append("\" y1=\"").Append(N(Y(v))).Append("\" y2=\"").Append(N(Y(v)))
                  .Append("\" stroke=\"#e3e7ee\"/><text x=\"").Append(L - 6).Append("\" y=\"").Append(N(Y(v) + 4)).Append("\" font-size=\"10\" fill=\"#8a93a3\" text-anchor=\"end\">")
                  .Append(v).Append("%</text>");
            sb.Append("<text x=\"").Append(L).Append("\" y=\"").Append(H - 6).Append("\" font-size=\"10\" fill=\"#8a93a3\">")
              .Append(DateTimeOffset.FromUnixTimeSeconds(from).ToLocalTime().ToString("MM/dd")).Append("</text>");
            sb.Append("<text x=\"").Append(W - R).Append("\" y=\"").Append(H - 6).Append("\" font-size=\"10\" fill=\"#8a93a3\" text-anchor=\"end\">")
              .Append(DateTimeOffset.FromUnixTimeSeconds(to).ToLocalTime().ToString("MM/dd")).Append("</text>");
            void Line(List<(long T, double V)> pts, string dash, double width)
            {
                if (pts.Count == 0) return;
                var d = string.Join(" ", pts.Select(p => N(X(p.T)) + "," + N(Y(p.V))));
                sb.Append("<polyline points=\"").Append(d).Append("\" fill=\"none\" stroke=\"").Append(color).Append("\" stroke-width=\"").Append(N(width))
                  .Append("\" stroke-linejoin=\"round\"").Append(dash).Append("/>");
            }
            Line(week, " stroke-dasharray=\"5 4\" opacity=\"0.7\"", 1.6);
            Line(five, "", 1.8);
            sb.Append("</svg>");
            return sb.ToString();
        }

        static double NiceCeil(double v)
        {
            double p = Math.Pow(10, Math.Floor(Math.Log10(v)));
            foreach (var m in new[] { 1, 2, 2.5, 5, 10 }) if (m * p >= v) return m * p;
            return 10 * p;
        }
    }
}
