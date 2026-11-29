using System;
using System.IO;
using System.Reflection;
using System.Text;

namespace UsageBuddy
{
    /// <summary>
    /// 錯誤紀錄：%APPDATA%\UsageBuddy\error.log。
    /// 超過 1 MB 會改名成 error.old.log 再重新開始，不會無限變大。
    /// </summary>
    public static class ErrorLog
    {
        static readonly object Lock = new object();

        public static string FilePath => Path.Combine(AppPaths.DataDir, "error.log");

        public static string Version =>
            Assembly.GetExecutingAssembly().GetName().Version?.ToString(3) ?? "?";

        public static void Write(string where, Exception ex) => Write(where + "\n" + ex);

        public static void Write(string message)
        {
            try
            {
                lock (Lock)
                {
                    var f = FilePath;
                    if (File.Exists(f) && new FileInfo(f).Length > 1024 * 1024)
                    {
                        var old = Path.Combine(AppPaths.DataDir, "error.old.log");
                        File.Copy(f, old, true);
                        File.Delete(f);
                    }
                    File.AppendAllText(f,
                        DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  [v" + Version + "]  " + message.TrimEnd() + "\n",
                        new UTF8Encoding(false));
                }
            }
            catch { }
        }
    }
}
