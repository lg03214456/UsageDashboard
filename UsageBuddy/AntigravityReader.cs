using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;

namespace UsageBuddy
{
    /// <summary>Antigravity 的額度：Gemini、Claude/GPT 兩個額度池、Argon，以及 AI 點數。</summary>
    public class AntigravityData
    {
        public ProviderLimits Gemini;
        public ProviderLimits Claude;          // Claude/GPT 共用同一個額度池
        public ProviderLimits Argon;           // Gemini 4 Argon 有自己獨立的額度
        public double? CreditsAvailable;
        public double? CreditsMonthly;
        /// <summary>agy 回報的每一個額度項目（原樣列出，方便核對分類）。</summary>
        public List<(string Id, string Name, LimitWindow W)> Buckets = new List<(string, string, LimitWindow)>();
        public long CapturedAt;
    }

    /// <summary>
    /// 讀取 Antigravity 的額度：使用 Antigravity CLI（agy）官方的「自訂狀態列」功能。
    /// agy 每次狀態改變時，會把包含 quota 欄位的 JSON 傳給「UsageBuddy.exe --agv-statusline」，
    /// 小額只存額度和重置時間到 %APPDATA%\UsageBuddy\limits-agv.json（不存 email 或其他個人資料）。
    /// 不碰 Google 帳號登入、不連網路、不另外吃額度。
    /// </summary>
    public static class AntigravityReader
    {
        public static string LastStatus { get; private set; } = "";

        static string LimitsFile => Path.Combine(AppPaths.DataDir, "limits-agv.json");

        /// <summary>讀 limits-agv.json。還沒有資料時回傳 null（LastStatus 會寫原因）。</summary>
        public static AntigravityData Read()
        {
            try
            {
                if (!File.Exists(LimitsFile))
                {
                    LastStatus = CliTools.FindAgy() == null
                        ? "需要安裝 Antigravity CLI（agy），請到設定導覽按「一鍵安裝」"
                        : !AgySetup.IsConfigured()
                            ? "請到設定導覽按「設定 agy 狀態列」"
                            : "已設定好，下次使用 agy 時就會收到額度";
                    return null;
                }
                using var doc = JsonDocument.Parse(File.ReadAllText(LimitsFile));
                var root = doc.RootElement;
                var data = new AntigravityData { CapturedAt = (long)(JsonUtil.Num(root, "captured_at") ?? 0) };
                if (JsonUtil.TryGet(root, "quota", out var quota)) ParseQuota(quota, data);
                if (data.Gemini == null && data.Claude == null && data.Argon == null && data.CreditsAvailable == null)
                {
                    LastStatus = "agy 有傳資料過來，但裡面沒有額度資訊";
                    return null;
                }
                LastStatus = "OK";
                return data;
            }
            catch (Exception ex)
            {
                LastStatus = "讀取失敗：" + ex.Message;
                return null;
            }
        }

        /// <summary>
        /// quota 物件：{ "額度ID": { remaining_fraction 或 remaining_amount, reset_time, reset_in_seconds, disabled } }。
        /// 依 ID 分到 Gemini / Claude/GPT / Argon，名稱含 week 的是每週額度，其他當 5 小時額度。
        /// </summary>
        static void ParseQuota(JsonElement quota, AntigravityData data)
        {
            if (quota.ValueKind != JsonValueKind.Object) return;
            var best = new Dictionary<string, LimitWindow>();
            foreach (var p in quota.EnumerateObject())
            {
                var b = p.Value;
                if (b.ValueKind != JsonValueKind.Object) continue;
                if (b.TryGetProperty("disabled", out var dis) && dis.ValueKind == JsonValueKind.True) continue;
                string id = p.Name.ToLowerInvariant();

                var fraction = JsonUtil.Num(b, "remaining_fraction");
                if (fraction == null)
                {
                    // 只有剩餘數量（例如 AI 點數）
                    var amount = JsonUtil.Num(b, "remaining_amount");
                    if (amount != null && id.Contains("credit")) data.CreditsAvailable = amount;
                    continue;
                }

                // Argon 要先判斷：它的名稱裡也可能有 Gemini
                string pool = id.Contains("argon") ? "argon"
                            : id.Contains("gemini") ? "gemini"
                            : (id.StartsWith("3p-", StringComparison.Ordinal) || id.Contains("claude") || id.Contains("gpt") || id.Contains("anthropic") || id.Contains("openai")) ? "claude"
                            : null;
                string kind = id.Contains("week") ? "week" : "5h";

                long? reset = null;
                var rt = JsonUtil.Str(b, "reset_time");
                // 還沒用過的額度，agy 會回報 1970 年 / 0 秒，代表還沒開始計時
                if (rt != null && DateTimeOffset.TryParse(rt, System.Globalization.CultureInfo.InvariantCulture,
                        System.Globalization.DateTimeStyles.AssumeUniversal, out var dto) && dto.Year >= 2000)
                    reset = dto.ToUnixTimeSeconds();
                else if (JsonUtil.Num(b, "reset_in_seconds") is double secs && secs > 0 && data.CapturedAt > 0)
                    reset = data.CapturedAt + (long)secs;

                var w = new LimitWindow { Used = Math.Max(0, Math.Min(100, (1 - fraction.Value) * 100)), ResetsAt = reset };
                data.Buckets.Add((p.Name, BucketName(pool, kind), w));
                if (pool == null) continue;
                string key = pool + "|" + kind;
                if (!best.TryGetValue(key, out var cur) || w.Remaining < cur.Remaining) best[key] = w;   // 同一類取最低的
            }
            data.Gemini = Make(best, "gemini", data.CapturedAt);
            data.Claude = Make(best, "claude", data.CapturedAt);
            data.Argon = Make(best, "argon", data.CapturedAt);
        }

        static string BucketName(string pool, string kind)
        {
            string k = kind == "week" ? "Week" : "5h";
            return pool switch
            {
                "gemini" => "Gemini " + k,
                "claude" => "Claude/GPT " + k,
                "argon" => "Argon " + k,
                _ => "其他"
            };
        }

        static ProviderLimits Make(Dictionary<string, LimitWindow> best, string pool, long t)
        {
            best.TryGetValue(pool + "|5h", out var five);
            best.TryGetValue(pool + "|week", out var week);
            if (five == null && week == null) return null;
            return new ProviderLimits { FiveHour = five, Week = week, CapturedAt = t };
        }

        // ---------------- 每日 token（從 agy 狀態列累計） ----------------

        public static string TokensFile => Path.Combine(AppPaths.DataDir, "agv-tokens.json");

        /// <summary>
        /// agy 每次傳來的 context_window 有這個對話「到目前為止」的輸入、輸出 token。
        /// 記住每個對話上次的總數，把增加的部分算進今天。只存數字，不存對話內容。
        /// </summary>
        static void RecordTokens(JsonElement root)
        {
            string session = FindSession(root);
            long total = FindTotalTokens(root);
            if (string.IsNullOrEmpty(session) || total <= 0) return;

            var sessions = new Dictionary<string, (long total, long seen)>();
            var days = new Dictionary<string, long>();
            if (File.Exists(TokensFile))
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(TokensFile));
                if (JsonUtil.TryGet(doc.RootElement, "sessions", out var ss) && ss.ValueKind == JsonValueKind.Object)
                    foreach (var p in ss.EnumerateObject())
                        sessions[p.Name] = ((long)(JsonUtil.Num(p.Value, "total") ?? 0), (long)(JsonUtil.Num(p.Value, "seen") ?? 0));
                if (JsonUtil.TryGet(doc.RootElement, "days", out var ds) && ds.ValueKind == JsonValueKind.Object)
                    foreach (var p in ds.EnumerateObject())
                        if (p.Value.ValueKind == JsonValueKind.Number) days[p.Name] = p.Value.GetInt64();
            }

            long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            sessions.TryGetValue(session, out var last);
            long delta = total - last.total;
            if (delta == 0) return;
            if (delta > 0)
            {
                string today = DateTime.Now.ToString("yyyy-MM-dd");
                days[today] = (days.TryGetValue(today, out var v) ? v : 0) + delta;
            }
            sessions[session] = (total, now);   // 總數變小（例如對話被壓縮）就從新的數字重新算

            // 只保留最近 30 天
            var sb = new StringBuilder("{\"sessions\":{");
            bool first = true;
            foreach (var kv in sessions)
            {
                if (now - kv.Value.seen > 30 * 86400) continue;
                if (!first) sb.Append(',');
                first = false;
                sb.Append(JsonSerializer.Serialize(kv.Key)).Append(":{\"total\":").Append(kv.Value.total).Append(",\"seen\":").Append(kv.Value.seen).Append('}');
            }
            sb.Append("},\"days\":{");
            first = true;
            string cutoff = DateTime.Now.AddDays(-30).ToString("yyyy-MM-dd");
            foreach (var kv in days)
            {
                if (string.CompareOrdinal(kv.Key, cutoff) < 0) continue;
                if (!first) sb.Append(',');
                first = false;
                sb.Append('"').Append(kv.Key).Append("\":").Append(kv.Value);
            }
            sb.Append("}}");
            Directory.CreateDirectory(AppPaths.DataDir);
            var tmp = TokensFile + ".tmp";
            File.WriteAllText(tmp, sb.ToString());
            File.Move(tmp, TokensFile, true);
        }

        /// <summary>找這個對話的識別碼（agy 不同版本的欄位名稱可能不一樣）。</summary>
        static string FindSession(JsonElement root)
        {
            foreach (var k in new[] { "session_id", "sessionId", "conversation_id", "conversationId", "cascade_id", "cascadeId", "trajectory_id", "transcript_path" })
            {
                var v = FindString(root, k, 0);
                if (!string.IsNullOrEmpty(v)) return v;
            }
            return null;
        }

        static string FindString(JsonElement e, string key, int depth)
        {
            if (depth > 3 || e.ValueKind != JsonValueKind.Object) return null;
            foreach (var p in e.EnumerateObject())
            {
                if (p.Name.Equals(key, StringComparison.OrdinalIgnoreCase) && p.Value.ValueKind == JsonValueKind.String) return p.Value.GetString();
                var inner = FindString(p.Value, key, depth + 1);
                if (inner != null) return inner;
            }
            return null;
        }

        /// <summary>
        /// 找這個對話「到目前為止」的 token 總數：
        /// 優先用 total_input_tokens + total_output_tokens；沒有的話用 total_tokens / used_tokens 這類欄位。
        /// 名稱裡有 max、limit、size、remaining 的是上限，不算。
        /// </summary>
        static long FindTotalTokens(JsonElement root)
        {
            var nums = new List<(string path, string name, double v)>();
            CollectNumbers(root, "", nums, 0);
            bool Skip(string n) => n.Contains("max") || n.Contains("limit") || n.Contains("size") || n.Contains("remaining") || n.Contains("percent") || n.Contains("fraction");
            var tok = nums.Where(x => x.name.Contains("token") && !Skip(x.name)).ToList();
            double inT = tok.Where(x => x.name.Contains("total") && x.name.Contains("input")).Sum(x => x.v);
            double outT = tok.Where(x => x.name.Contains("total") && x.name.Contains("output")).Sum(x => x.v);
            if (inT + outT > 0) return (long)(inT + outT);
            var tot = tok.FirstOrDefault(x => x.name == "total_tokens" || x.name == "totaltokens" || x.name == "used_tokens" || x.name == "tokens_used");
            if (tot.name != null) return (long)tot.v;
            inT = tok.Where(x => x.name.Contains("input")).Sum(x => x.v);
            outT = tok.Where(x => x.name.Contains("output")).Sum(x => x.v);
            return (long)(inT + outT);
        }

        static void CollectNumbers(JsonElement e, string path, List<(string, string, double)> list, int depth)
        {
            if (depth > 4) return;
            if (e.ValueKind == JsonValueKind.Object)
                foreach (var p in e.EnumerateObject())
                {
                    if (p.Name == "quota") continue;   // 額度另外處理
                    if (p.Value.ValueKind == JsonValueKind.Number) list.Add((path + "/" + p.Name, p.Name.ToLowerInvariant(), p.Value.GetDouble()));
                    else CollectNumbers(p.Value, path + "/" + p.Name, list, depth + 1);
                }
        }

        /// <summary>
        /// 診斷用：記下 agy 傳來的「欄位名稱和型態」（不記內容；只有名稱含 token 的數字會記下數值），
        /// 存在 agv-statusline-keys.txt，方便對上 token 欄位。
        /// </summary>
        static void SaveKeys(JsonElement root)
        {
            var sb = new StringBuilder();
            void Walk(JsonElement e, string path, int depth)
            {
                if (depth > 4) return;
                if (e.ValueKind == JsonValueKind.Object)
                    foreach (var p in e.EnumerateObject())
                    {
                        if (p.Name == "quota") { sb.Append(path).Append("/quota : object（額度，另外處理）\n"); continue; }
                        var k = p.Value.ValueKind;
                        if (k == JsonValueKind.Object || (k == JsonValueKind.Array && depth < 2)) { sb.Append(path).Append('/').Append(p.Name).Append(" : ").Append(k).Append('\n'); Walk(p.Value, path + "/" + p.Name, depth + 1); }
                        else
                        {
                            sb.Append(path).Append('/').Append(p.Name).Append(" : ").Append(k);
                            if (k == JsonValueKind.Number && p.Name.IndexOf("token", StringComparison.OrdinalIgnoreCase) >= 0) sb.Append(" = ").Append(p.Value.GetRawText());
                            sb.Append('\n');
                        }
                    }
            }
            Walk(root, "", 0);
            File.WriteAllText(Path.Combine(AppPaths.DataDir, "agv-statusline-keys.txt"), sb.ToString());
        }

        /// <summary>讀每日 token：日期（yyyy-MM-dd）→ token 數。</summary>
        public static Dictionary<string, long> ReadDailyTokens()
        {
            var days = new Dictionary<string, long>();
            try
            {
                if (!File.Exists(TokensFile)) return days;
                using var doc = JsonDocument.Parse(File.ReadAllText(TokensFile));
                if (JsonUtil.TryGet(doc.RootElement, "days", out var ds) && ds.ValueKind == JsonValueKind.Object)
                    foreach (var p in ds.EnumerateObject())
                        if (p.Value.ValueKind == JsonValueKind.Number) days[p.Name] = p.Value.GetInt64();
            }
            catch { }
            return days;
        }

        // ---------------- agy 狀態列模式 ----------------

        /// <summary>
        /// 被 agy 當成狀態列指令呼叫（UsageBuddy.exe --agv-statusline）：
        /// 1) 只把 quota 欄位存到 limits-agv.json
        /// 2) 印出「AGV Gemini 85% · Claude 62%」顯示在 agy 底部
        /// </summary>
        public static int RunStatusLine()
        {
            string input;
            try
            {
                using var reader = new StreamReader(Console.OpenStandardInput(), new UTF8Encoding(false));
                input = reader.ReadToEnd();
            }
            catch { input = ""; }

            string note = "沒有 quota 欄位（可能 agy 還在啟動，或還沒登入）";
            string line = "";
            try
            {
                using var doc = JsonDocument.Parse(string.IsNullOrWhiteSpace(input) ? "{}" : input);
                try { SaveKeys(doc.RootElement); } catch { }
                try { RecordTokens(doc.RootElement); } catch (Exception ex) { ErrorLog.Write("agy token 統計", ex); }
                if (JsonUtil.TryGet(doc.RootElement, "quota", out var quota)
                    && quota.ValueKind == JsonValueKind.Object && quota.EnumerateObject().GetEnumerator().MoveNext())
                {
                    long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
                    // 只存 quota，不存 email、對話內容等其他欄位
                    var json = "{\"captured_at\":" + now + ",\"quota\":" + quota.GetRawText() + "}";
                    Directory.CreateDirectory(AppPaths.DataDir);
                    var tmp = LimitsFile + ".tmp";
                    File.WriteAllText(tmp, json);
                    File.Move(tmp, LimitsFile, true);

                    var data = new AntigravityData { CapturedAt = now };
                    ParseQuota(quota, data);
                    var parts = new List<string>();
                    string Pct(ProviderLimits p) => p == null ? null : Math.Round((p.FiveHour ?? p.Week).Remaining) + "%";
                    if (Pct(data.Gemini) is string g) parts.Add("Gemini " + g);
                    if (Pct(data.Claude) is string c) parts.Add("Claude " + c);
                    if (Pct(data.Argon) is string a) parts.Add("Argon " + a);
                    line = parts.Count > 0 ? "AGV " + string.Join(" · ", parts) : "";
                    var ids = new List<string>();
                    foreach (var p in quota.EnumerateObject()) ids.Add(p.Name);
                    note = "OK 已收到額度：" + string.Join(", ", ids);
                }
            }
            catch (Exception ex) { note = "讀取失敗：" + ex.Message; ErrorLog.Write("agy 狀態列模式", ex); }

            // 診斷紀錄：只記時間和額度 ID，方便確認 agy 有沒有呼叫到這裡
            try
            {
                File.WriteAllText(Path.Combine(AppPaths.DataDir, "agv-statusline-last.txt"),
                    DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  agy 有呼叫小額\n" + note + "\n");
            }
            catch { }

            try
            {
                var bytes = new UTF8Encoding(false).GetBytes(line);
                using var stdout = Console.OpenStandardOutput();
                stdout.Write(bytes, 0, bytes.Length);
            }
            catch { }
            return 0;
        }
    }
}
