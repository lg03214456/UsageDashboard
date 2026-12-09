using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace UsageBuddy
{
    /// <summary>
    /// 偵測「現在最前面的視窗是不是全螢幕」（遊戲、影片、簡報），而且跟小額在同一個螢幕上。
    /// </summary>
    public static class Fullscreen
    {
        [StructLayout(LayoutKind.Sequential)] struct RECT { public int Left, Top, Right, Bottom; }

        [StructLayout(LayoutKind.Sequential)]
        struct MONITORINFO { public int cbSize; public RECT rcMonitor, rcWork; public uint dwFlags; }

        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
        [DllImport("user32.dll")] static extern IntPtr MonitorFromWindow(IntPtr h, uint flags);
        [DllImport("user32.dll")] static extern bool GetMonitorInfo(IntPtr hMon, ref MONITORINFO mi);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder sb, int max);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int index);
        const uint MONITOR_DEFAULTTONEAREST = 2;
        const int GWL_STYLE = -16;
        const int WS_CAPTION = 0x00C00000, WS_MAXIMIZE = 0x01000000;

        static readonly uint MyPid = (uint)Environment.ProcessId;

        /// <summary>最前面的視窗是全螢幕，而且跟 myWindow 在同一個螢幕上。</summary>
        public static bool IsActiveOnSameMonitor(IntPtr myWindow)
        {
            try
            {
                var fg = GetForegroundWindow();
                if (fg == IntPtr.Zero || !IsWindowVisible(fg)) return false;
                GetWindowThreadProcessId(fg, out var pid);
                if (pid == MyPid) return false;   // 是小額自己

                // 桌面、工作列不算
                var cls = new StringBuilder(64);
                GetClassName(fg, cls, cls.Capacity);
                switch (cls.ToString())
                {
                    case "Progman": case "WorkerW": case "Shell_TrayWnd": case "Shell_SecondaryTrayWnd": return false;
                }

                // 一般「最大化」的視窗（有標題列）不算全螢幕；工作列設成自動隱藏時才不會誤判
                int style = GetWindowLong(fg, GWL_STYLE);
                if ((style & WS_MAXIMIZE) != 0 && (style & WS_CAPTION) == WS_CAPTION) return false;

                var mon = MonitorFromWindow(fg, MONITOR_DEFAULTTONEAREST);
                if (myWindow != IntPtr.Zero && MonitorFromWindow(myWindow, MONITOR_DEFAULTTONEAREST) != mon) return false;
                var mi = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };
                if (!GetMonitorInfo(mon, ref mi) || !GetWindowRect(fg, out var r)) return false;

                // 視窗蓋滿整個螢幕（包含工作列的位置）才算全螢幕
                return r.Left <= mi.rcMonitor.Left && r.Top <= mi.rcMonitor.Top
                    && r.Right >= mi.rcMonitor.Right && r.Bottom >= mi.rcMonitor.Bottom;
            }
            catch { return false; }
        }
    }
}
