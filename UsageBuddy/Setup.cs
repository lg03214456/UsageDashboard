using System;
using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Windows;
using Microsoft.Win32;

namespace UsageBuddy
{
    /// <summary>開機自動啟動（寫入目前使用者的 Run 機碼）。</summary>
    public static class AutoStart
    {
        const string Key = @"Software\Microsoft\Windows\CurrentVersion\Run";
        const string Name = "UsageBuddy";

        public static bool IsOn()
        {
            try
            {
                using var k = Registry.CurrentUser.OpenSubKey(Key);
                return k?.GetValue(Name) != null;
            }
            catch { return false; }
        }

        public static void Set(bool on)
        {
            try
            {
                using var k = Registry.CurrentUser.CreateSubKey(Key);
                if (on) k.SetValue(Name, "\"" + Environment.ProcessPath + "\"");
                else k.DeleteValue(Name, false);
            }
            catch (Exception ex)
            {
                MessageBox.Show("設定開機啟動失敗：" + ex.Message, "額度小幫手");
            }
        }
    }

    /// <summary>
    /// 幫使用者把 Claude Code 的 statusLine 指到這個 exe（會先詢問、並備份原檔）。
    /// </summary>
    public static class ClaudeSetup
    {
        static string SettingsPath => Path.Combine(AppPaths.ClaudeHome, "settings.json");

        [System.Runtime.InteropServices.DllImport("kernel32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
        static extern uint GetShortPathName(string longPath, System.Text.StringBuilder shortPath, uint bufferSize);

        /// <summary>
        /// 狀態列指令。Claude Code 在 Windows 可能用 Git Bash、CMD 或 PowerShell 執行它，
        /// 有空格的路徑加引號在 PowerShell 會失敗，所以改用沒有空格的 8.3 短路徑、不加引號。
        /// </summary>
        static string Command
        {
            get
            {
                var path = Environment.ProcessPath;
                if (path.Contains(' '))
                {
                    var sb = new System.Text.StringBuilder(1024);
                    if (GetShortPathName(path, sb, (uint)sb.Capacity) > 0 && !sb.ToString().Contains(' '))
                        path = sb.ToString();
                }
                path = path.Replace('\\', '/');
                return (path.Contains(' ') ? "\"" + path + "\"" : path) + " --statusline";
            }
        }

        public static bool PathHasSpaceProblem => Command.StartsWith("\"");

        public static bool IsConfigured()
        {
            try
            {
                if (!File.Exists(SettingsPath)) return false;
                var node = JsonNode.Parse(File.ReadAllText(SettingsPath));
                var cmd = node?["statusLine"]?["command"]?.GetValue<string>();
                return cmd != null && cmd.IndexOf("--statusline", StringComparison.OrdinalIgnoreCase) >= 0
                       && (cmd.IndexOf("UsageBuddy", StringComparison.OrdinalIgnoreCase) >= 0 || cmd.IndexOf("USAGEB~", StringComparison.OrdinalIgnoreCase) >= 0);
            }
            catch { return false; }
        }

        /// <summary>移除指向額度小幫手的 statusLine（其他人的設定不動），回傳結果說明。</summary>
        public static string Remove()
        {
            try
            {
                if (!File.Exists(SettingsPath)) return "・Claude Code 設定檔不存在，不用處理";
                var root = JsonNode.Parse(File.ReadAllText(SettingsPath)) as JsonObject;
                if (root == null) return "・Claude Code 設定檔格式無法辨識，沒有修改";
                if (!IsConfigured()) return "・Claude Code 狀態列不是額度小幫手設定的，保留不動";
                File.Copy(SettingsPath, SettingsPath + ".bak-" + DateTime.Now.ToString("yyyyMMddHHmmss"));
                root.Remove("statusLine");
                File.WriteAllText(SettingsPath, root.ToJsonString(new JsonSerializerOptions
                {
                    WriteIndented = true,
                    Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
                }));
                return "✓ 已從 Claude Code 設定檔移除狀態列（原檔已備份）";
            }
            catch (Exception ex) { return "✗ Claude Code 設定檔處理失敗：" + ex.Message; }
        }

        public static void Run()
        {
            JsonObject root;
            string existing = null;
            try
            {
                if (File.Exists(SettingsPath))
                {
                    root = JsonNode.Parse(File.ReadAllText(SettingsPath)) as JsonObject;
                    if (root == null) throw new Exception("格式不是 JSON 物件");
                    existing = root["statusLine"]?["command"]?.ToString();
                }
                else root = new JsonObject();
            }
            catch (Exception ex)
            {
                MessageBox.Show("無法讀取 " + SettingsPath + "\n\n" + ex.Message + "\n\n請先修正這個檔案，或依 README 手動設定。",
                    "額度小幫手", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            var msg = "要讓 Claude Code 把額度資料交給額度小幫手嗎？\n\n"
                    + "會修改：" + SettingsPath + "\n"
                    + "設定 statusLine 為：\n" + Command + "\n\n"
                    + (existing != null ? "⚠ 你目前已經有狀態列設定，會被取代：\n" + existing + "\n\n" : "")
                    + "原檔會先備份成 settings.json.bak-日期時間。\n"
                    + (PathHasSpaceProblem ? "⚠ exe 所在的路徑有空格，Claude Code 可能無法執行。建議把 exe 移到沒有空格的資料夾（例如 C:\\Tools）再設定。\n" : "")
                    + "注意：之後如果搬動 exe 的位置，需要重新設定一次。";
            if (MessageBox.Show(msg, "額度小幫手", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;

            try
            {
                Directory.CreateDirectory(AppPaths.ClaudeHome);
                if (File.Exists(SettingsPath))
                    File.Copy(SettingsPath, SettingsPath + ".bak-" + DateTime.Now.ToString("yyyyMMddHHmmss"));
                root["statusLine"] = new JsonObject { ["type"] = "command", ["command"] = Command };
                File.WriteAllText(SettingsPath, root.ToJsonString(new JsonSerializerOptions
                {
                    WriteIndented = true,
                    Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
                }));
                MessageBox.Show("完成！在 Claude Code 送出一則訊息後，小人物就會拿到 Claude 的額度。\n（已開著的 Claude Code 可能要重新啟動。）",
                    "額度小幫手", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show("寫入失敗：" + ex.Message, "額度小幫手", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }
    }

    /// <summary>
    /// 幫使用者把 Antigravity CLI（agy）的 statusLine 指到這個 exe（會先詢問、並備份原檔）。
    /// 設定檔：%USERPROFILE%\.gemini\antigravity-cli\settings.json（官方文件的位置）。
    /// 使用 stack_with_default，agy 原本的狀態列會保留，小額的額度顯示在下面一行。
    /// </summary>
    public static class AgySetup
    {
        static string Dir => Path.Combine(AppPaths.Home, ".gemini", "antigravity-cli");
        static string SettingsPath => Path.Combine(Dir, "settings.json");

        [System.Runtime.InteropServices.DllImport("kernel32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
        static extern uint GetShortPathName(string longPath, System.Text.StringBuilder shortPath, uint bufferSize);

        /// <summary>agy 在 Windows 用 cmd /c 執行，路徑有空格時改用 8.3 短路徑。</summary>
        static string Command
        {
            get
            {
                var path = Environment.ProcessPath;
                if (path.Contains(' '))
                {
                    var sb = new System.Text.StringBuilder(1024);
                    if (GetShortPathName(path, sb, (uint)sb.Capacity) > 0 && !sb.ToString().Contains(' '))
                        path = sb.ToString();
                }
                return (path.Contains(' ') ? "\"" + path + "\"" : path) + " --agv-statusline";
            }
        }

        static readonly JsonSerializerOptions Pretty = new JsonSerializerOptions
        {
            WriteIndented = true,
            Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
        };

        public static bool IsConfigured()
        {
            try
            {
                if (!File.Exists(SettingsPath)) return false;
                var cmd = JsonNode.Parse(File.ReadAllText(SettingsPath))?["statusLine"]?["command"]?.GetValue<string>();
                return cmd != null && cmd.IndexOf("--agv-statusline", StringComparison.OrdinalIgnoreCase) >= 0;
            }
            catch { return false; }
        }

        public static void Run()
        {
            JsonObject root;
            string existing = null;
            try
            {
                if (File.Exists(SettingsPath))
                {
                    root = JsonNode.Parse(File.ReadAllText(SettingsPath)) as JsonObject;
                    if (root == null) throw new Exception("格式不是 JSON 物件");
                    existing = root["statusLine"]?["command"]?.ToString();
                }
                else root = new JsonObject();
            }
            catch (Exception ex)
            {
                MessageBox.Show("無法讀取 " + SettingsPath + "\n\n" + ex.Message, "額度小幫手", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            var msg = "要讓 Antigravity CLI（agy）把額度資料交給額度小幫手嗎？\n\n"
                    + "會修改：" + SettingsPath + "\n"
                    + "設定 statusLine 為：\n" + Command + "\n\n"
                    + (existing != null ? "⚠ 你目前已經有 agy 狀態列設定，會被取代：\n" + existing + "\n\n" : "")
                    + "agy 原本的狀態列會保留，額度會顯示在它下面一行。\n"
                    + "原檔會先備份成 settings.json.bak-日期時間。\n"
                    + "注意：之後如果搬動 exe 的位置，需要重新設定一次。";
            if (MessageBox.Show(msg, "額度小幫手", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;

            try
            {
                Directory.CreateDirectory(Dir);
                if (File.Exists(SettingsPath))
                    File.Copy(SettingsPath, SettingsPath + ".bak-" + DateTime.Now.ToString("yyyyMMddHHmmss"));
                root["statusLine"] = new JsonObject
                {
                    ["type"] = "command",
                    ["command"] = Command,
                    ["stack_with_default"] = true
                };
                File.WriteAllText(SettingsPath, root.ToJsonString(Pretty));
                MessageBox.Show("完成！打開 agy 使用一下，小人物就會拿到 Antigravity 的額度。\n（已開著的 agy 要先輸入 /quit 再重新打開。）",
                    "額度小幫手", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show("寫入失敗：" + ex.Message, "額度小幫手", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        /// <summary>移除指向額度小幫手的 statusLine（其他設定不動）。</summary>
        public static string Remove()
        {
            try
            {
                if (!File.Exists(SettingsPath)) return "・agy 設定檔不存在，不用處理";
                if (!IsConfigured()) return "・agy 狀態列不是額度小幫手設定的，保留不動";
                var root = JsonNode.Parse(File.ReadAllText(SettingsPath)) as JsonObject;
                if (root == null) return "・agy 設定檔格式無法辨識，沒有修改";
                File.Copy(SettingsPath, SettingsPath + ".bak-" + DateTime.Now.ToString("yyyyMMddHHmmss"));
                root.Remove("statusLine");
                File.WriteAllText(SettingsPath, root.ToJsonString(Pretty));
                return "✓ 已從 agy 設定檔移除狀態列（原檔已備份）";
            }
            catch (Exception ex) { return "✗ agy 設定檔處理失敗：" + ex.Message; }
        }
    }

    /// <summary>解除安裝：關閉開機啟動、移除 Claude Code 狀態列設定、刪除資料資料夾。</summary>
    public static class Uninstaller
    {
        public static bool Run()
        {
            var dataDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "UsageBuddy");
            var msg = "確定要解除安裝額度小幫手嗎？會做以下事情：\n\n"
                    + "1. 關閉開機自動啟動\n"
                    + "2. 從 Claude Code 和 agy 的設定檔移除額度小幫手的狀態列（會先備份；別的狀態列設定不動）\n"
                    + "3. 刪除資料資料夾：" + dataDir + "\n"
                    + "4. 結束程式\n\n"
                    + "Claude Code、Codex、agy 本身的紀錄不會被刪除。\n"
                    + "完成後，把 UsageBuddy.exe 刪掉就移除乾淨了。";
            if (MessageBox.Show(msg, "額度小幫手 - 解除安裝", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes)
                return false;

            var log = new System.Text.StringBuilder();

            if (AutoStart.IsOn()) AutoStart.Set(false);
            log.AppendLine(AutoStart.IsOn() ? "✗ 開機自動啟動關閉失敗" : "✓ 已關閉開機自動啟動");

            log.AppendLine(ClaudeSetup.Remove());
            log.AppendLine(AgySetup.Remove());

            try
            {
                if (Directory.Exists(dataDir)) Directory.Delete(dataDir, true);
                log.AppendLine("✓ 已刪除資料資料夾");
            }
            catch (Exception ex) { log.AppendLine("✗ 資料資料夾刪除失敗：" + ex.Message); }

            log.AppendLine();
            log.AppendLine("程式即將結束。最後請自己刪除 UsageBuddy.exe。");
            MessageBox.Show(log.ToString(), "額度小幫手 - 解除安裝完成", MessageBoxButton.OK, MessageBoxImage.Information);
            return true;
        }
    }
}
