using System;
using System.Diagnostics;
using System.IO;
using System.Text;

namespace UsageBuddy
{
    /// <summary>找 Codex CLI、Antigravity CLI（agy），以及一鍵安裝三個 CLI。</summary>
    public static class CliTools
    {
        static string InPath(params string[] names)
        {
            // 也讀「使用者」的 PATH：剛裝好的工具，小額這個程式的 PATH 還是舊的
            var all = (Environment.GetEnvironmentVariable("PATH") ?? "") + ";" +
                      (Environment.GetEnvironmentVariable("PATH", EnvironmentVariableTarget.User) ?? "");
            foreach (var dir in all.Split(';'))
            {
                foreach (var n in names)
                {
                    try
                    {
                        var p = Path.Combine(dir.Trim(), n);
                        if (File.Exists(p)) return p;
                    }
                    catch { }
                }
            }
            return null;
        }

        static string FirstExisting(params string[] paths)
        {
            foreach (var p in paths) if (File.Exists(p)) return p;
            return null;
        }

        public static string FindCodex() =>
            FirstExisting(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "npm", "codex.cmd"))
            ?? InPath("codex.exe", "codex.cmd");

        public static string FindAgy()
        {
            var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            return FirstExisting(
                       Path.Combine(AppPaths.Home, ".local", "bin", "agy.exe"),
                       Path.Combine(local, "Programs", "agy", "agy.exe"),
                       Path.Combine(local, "Programs", "antigravity-cli", "agy.exe"),
                       Path.Combine(AppPaths.Home, ".antigravity", "bin", "agy.exe"),
                       Path.Combine(AppPaths.Home, ".gemini", "antigravity-cli", "bin", "agy.exe"))
                   ?? InPath("agy.exe", "agy.cmd");
        }

        /// <summary>還沒裝的 CLI 名稱（給設定導覽顯示）。</summary>
        public static string[] Missing()
        {
            var list = new System.Collections.Generic.List<string>();
            if (ClaudePoller.FindClaude() == null) list.Add("Claude Code");
            if (FindCodex() == null) list.Add("Codex CLI");
            if (FindAgy() == null) list.Add("Antigravity CLI（agy）");
            return list.ToArray();
        }

        /// <summary>
        /// 打開一個看得到的 PowerShell 視窗跑安裝腳本（腳本內建在程式裡）。
        /// 不在背景偷偷安裝：使用者會看到每個步驟，並在視窗裡按 Y 確認。
        /// </summary>
        public static bool LaunchInstaller()
        {
            try
            {
                using var s = typeof(CliTools).Assembly.GetManifestResourceStream("install-cli.ps1");
                if (s == null) return false;
                using var r = new StreamReader(s, Encoding.UTF8, true);
                var script = r.ReadToEnd();
                Directory.CreateDirectory(AppPaths.DataDir);
                var path = Path.Combine(AppPaths.DataDir, "install-cli.ps1");
                File.WriteAllText(path, script, new UTF8Encoding(true));   // PowerShell 5 要 BOM 才讀得懂中文
                Process.Start(new ProcessStartInfo("powershell.exe",
                    "-NoProfile -ExecutionPolicy Bypass -File \"" + path + "\"")
                { UseShellExecute = true });
                return true;
            }
            catch (Exception ex)
            {
                ErrorLog.Write("開啟 CLI 安裝視窗", ex);
                return false;
            }
        }
    }
}
