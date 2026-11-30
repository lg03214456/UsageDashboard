using System;

namespace UsageBuddy
{
    /// <summary>小額的台詞。想改台詞就改這裡。</summary>
    public static class Lines
    {
        /// <summary>點兩下時說的話。</summary>
        public static string Poke(Random rnd) => Pick(rnd,
            "嘿嘿，被你戳到了～",
            "要看額度的話，點一下就好喔！",
            "我會一直幫你盯著 Claude 和 Codex 的！",
            "戳我也不會多出額度啦～",
            "今天也要記得休息喔！",
            "有什麼事嗎？我在這裡～",
            "再戳我就要躲起來了！");

        /// <summary>整點報時。</summary>
        public static string Chime(DateTime now, double? lowest)
        {
            string head = now.Hour.ToString("00") + ":00 了！";
            string extra = now.Hour switch
            {
                12 => "午餐時間，記得吃飯～",
                15 => "下午茶時間，起來動一動吧！",
                18 => "傍晚了，今天辛苦了～",
                0 => "已經半夜了，早點休息喔…",
                _ => ""
            };
            string quota = lowest.HasValue ? "額度最低還剩 " + Math.Round(lowest.Value) + "%。" : "";
            return head + extra + quota;
        }

        /// <summary>偶爾的閒聊：依照時段和心情。</summary>
        public static string Idle(DateTime now, Mood? mood, Random rnd)
        {
            // 一半機率說跟心情有關的話
            if (rnd.NextDouble() < .5)
            {
                switch (mood)
                {
                    case Mood.Happy: return Pick(rnd, "額度很充足，放心用吧！", "今天狀況很好喔～", "Claude 和 Codex 都還很有精神！");
                    case Mood.Tired: return Pick(rnd, "額度用了不少，要省著點用喔～", "有點累了…可以的話先休息一下？", "照這個速度，要注意額度喔！");
                    case Mood.Sleep: return Pick(rnd, "額度快見底了…我先瞇一下 zzZ", "等額度重置再叫醒我…");
                }
            }
            int h = now.Hour;
            if (h >= 6 && h < 11) return Pick(rnd, "早安～今天也一起加油！", "早上記得吃早餐喔！", "新的一天，額度滿滿～");
            if (h >= 11 && h < 14) return Pick(rnd, "快中午了，等一下記得吃飯～", "吃飽才有力氣寫程式！");
            if (h >= 14 && h < 18) return Pick(rnd, "下午容易累，起來伸個懶腰吧！", "喝口水休息一下～", "眼睛累了嗎？看看遠方吧！");
            if (h >= 18 && h < 23) return Pick(rnd, "晚上了，今天辛苦了！", "晚餐吃了嗎？", "別太晚睡喔～");
            return Pick(rnd, "這麼晚了，早點睡喔…", "熬夜對身體不好啦…");
        }

        static string Pick(Random rnd, params string[] items) => items[rnd.Next(items.Length)];
    }
}
