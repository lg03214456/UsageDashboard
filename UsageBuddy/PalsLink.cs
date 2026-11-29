using System;
using System.IO;
using System.Text.Json;

namespace UsageBuddy
{
    /// <summary>
    /// 桌面好朋友：跟其他桌面小人物（例如硬體小管家的小晶）互相報位置、打招呼。
    /// 每個小人物把自己的位置寫在 %APPDATA%\DesktopPals\&lt;id&gt;.json（螢幕實際像素）。
    /// 小晶靠近時會先打招呼，並把小額要回答的話寫在她的檔案裡（greet.to = "usagebuddy"）。
    /// </summary>
    public class PalsLink
    {
        public const string MyId = "usagebuddy";
        static string Dir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "DesktopPals");
        static string MyFile => Path.Combine(Dir, MyId + ".json");

        long lastGreetTs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

        public void Write(double x, double y, double w, double h, bool free, double? lowest, string mood)
        {
            try
            {
                Directory.CreateDirectory(Dir);
                var obj = new
                {
                    id = MyId,
                    name = "小額",
                    x = (int)x, y = (int)y, w = (int)w, h = (int)h,
                    ts = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
                    free,
                    lowest = lowest.HasValue ? Math.Round(lowest.Value) : (double?)null,
                    mood
                };
                var tmp = MyFile + ".tmp";
                // 預設編碼器會把中文寫成 \uXXXX，檔案只有 ASCII，任何程式讀都不會亂碼
                File.WriteAllText(tmp, JsonSerializer.Serialize(obj), new System.Text.UTF8Encoding(false));
                File.Move(tmp, MyFile, true);
            }
            catch { }
        }

        /// <summary>有沒有人跟小額打招呼？有的話回傳 (小額要回的話, 對方的名字, 對方的中心 X)。</summary>
        public (string reply, string from, double centerX)? PollGreeting()
        {
            try
            {
                if (!Directory.Exists(Dir)) return null;
                long now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
                foreach (var f in Directory.GetFiles(Dir, "*.json"))
                {
                    if (string.Equals(Path.GetFileName(f), MyId + ".json", StringComparison.OrdinalIgnoreCase)) continue;
                    try
                    {
                        using var doc = JsonDocument.Parse(File.ReadAllText(f, System.Text.Encoding.UTF8));
                        var o = doc.RootElement;
                        if (now - (long)(JsonUtil.Num(o, "ts") ?? 0) > 5000) continue;
                        if (!JsonUtil.TryGet(o, "greet", out var g)) continue;
                        if (JsonUtil.Str(g, "to") != MyId) continue;
                        long ts = (long)(JsonUtil.Num(g, "ts") ?? 0);
                        if (ts <= lastGreetTs || now - ts > 10000) continue;
                        lastGreetTs = ts;
                        double cx = (JsonUtil.Num(o, "x") ?? 0) + (JsonUtil.Num(o, "w") ?? 0) / 2;
                        return (JsonUtil.Str(g, "reply") ?? "嗨～", JsonUtil.Str(o, "name") ?? "朋友", cx);
                    }
                    catch { }
                }
            }
            catch { }
            return null;
        }

        public void Remove()
        {
            try { File.Delete(MyFile); } catch { }
        }
    }
}
