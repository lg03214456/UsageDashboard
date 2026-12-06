using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using Microsoft.Win32.SafeHandles;

namespace UsageBuddy
{
    /// <summary>
    /// 用 Windows 內建的「虛擬終端機」（ConPTY）在看不見的地方執行一個互動式程式。
    /// 程式會以為自己開在真正的終端機裡（例如 agy 的互動模式），但畫面不會出現。
    /// </summary>
    public sealed class PseudoConsole : IDisposable
    {
        [StructLayout(LayoutKind.Sequential)] struct COORD { public short X, Y; }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct STARTUPINFO
        {
            public int cb; public string lpReserved, lpDesktop, lpTitle;
            public int dwX, dwY, dwXSize, dwYSize, dwXCountChars, dwYCountChars, dwFillAttribute, dwFlags;
            public short wShowWindow, cbReserved2; public IntPtr lpReserved2, hStdInput, hStdOutput, hStdError;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct STARTUPINFOEX { public STARTUPINFO StartupInfo; public IntPtr lpAttributeList; }

        [StructLayout(LayoutKind.Sequential)]
        struct PROCESS_INFORMATION { public IntPtr hProcess, hThread; public int dwProcessId, dwThreadId; }

        [DllImport("kernel32.dll", SetLastError = true)]
        static extern int CreatePseudoConsole(COORD size, SafeFileHandle hInput, SafeFileHandle hOutput, uint flags, out IntPtr phPC);
        [DllImport("kernel32.dll")] static extern void ClosePseudoConsole(IntPtr hPC);
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool CreatePipe(out SafeFileHandle r, out SafeFileHandle w, IntPtr attr, int size);
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool InitializeProcThreadAttributeList(IntPtr list, int count, int flags, ref IntPtr size);
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool UpdateProcThreadAttribute(IntPtr list, uint flags, IntPtr attr, IntPtr value, IntPtr size, IntPtr prev, IntPtr retSize);
        [DllImport("kernel32.dll")] static extern void DeleteProcThreadAttributeList(IntPtr list);
        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        static extern bool CreateProcessW(string app, StringBuilder cmd, IntPtr pa, IntPtr ta, bool inherit, uint flags,
            IntPtr env, string dir, ref STARTUPINFOEX si, out PROCESS_INFORMATION pi);
        [DllImport("kernel32.dll")] static extern bool TerminateProcess(IntPtr h, uint code);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
        [DllImport("kernel32.dll")] static extern uint WaitForSingleObject(IntPtr h, uint ms);

        const uint EXTENDED_STARTUPINFO_PRESENT = 0x00080000;
        static readonly IntPtr PROC_THREAD_ATTRIBUTE_PSEUDOCONSOLE = (IntPtr)0x00020016;

        IntPtr hPC, attrList, hProcess, hThread;
        FileStream input, output;
        readonly StringBuilder log = new StringBuilder();
        Thread reader;

        /// <summary>目前為止程式印出來的文字（最多保留約 20000 字）。</summary>
        public string Output { get { lock (log) return log.ToString(); } }

        public static PseudoConsole Start(string commandLine, string workDir)
        {
            var pc = new PseudoConsole();
            pc.StartCore(commandLine, workDir);
            return pc;
        }

        void StartCore(string commandLine, string workDir)
        {
            if (!CreatePipe(out var inRead, out var inWrite, IntPtr.Zero, 0) ||
                !CreatePipe(out var outRead, out var outWrite, IntPtr.Zero, 0))
                throw new InvalidOperationException("建立管道失敗");

            int hr = CreatePseudoConsole(new COORD { X = 120, Y = 40 }, inRead, outWrite, 0, out hPC);
            if (hr != 0) throw new InvalidOperationException("這台電腦不支援虛擬終端機（需要 Windows 10 1809 以上）");
            inRead.Dispose();      // 已經交給虛擬終端機了
            outWrite.Dispose();

            input = new FileStream(inWrite, FileAccess.Write);
            output = new FileStream(outRead, FileAccess.Read);
            reader = new Thread(ReadLoop) { IsBackground = true };
            reader.Start();

            IntPtr size = IntPtr.Zero;
            InitializeProcThreadAttributeList(IntPtr.Zero, 1, 0, ref size);
            attrList = Marshal.AllocHGlobal(size);
            if (!InitializeProcThreadAttributeList(attrList, 1, 0, ref size))
                throw new InvalidOperationException("初始化屬性失敗");
            if (!UpdateProcThreadAttribute(attrList, 0, PROC_THREAD_ATTRIBUTE_PSEUDOCONSOLE, hPC, (IntPtr)IntPtr.Size, IntPtr.Zero, IntPtr.Zero))
                throw new InvalidOperationException("設定虛擬終端機失敗");

            var si = new STARTUPINFOEX();
            si.StartupInfo.cb = Marshal.SizeOf<STARTUPINFOEX>();
            si.lpAttributeList = attrList;
            if (!CreateProcessW(null, new StringBuilder(commandLine), IntPtr.Zero, IntPtr.Zero, false,
                    EXTENDED_STARTUPINFO_PRESENT, IntPtr.Zero, workDir, ref si, out var pi))
                throw new InvalidOperationException("啟動程式失敗（錯誤碼 " + Marshal.GetLastWin32Error() + "）");
            hProcess = pi.hProcess;
            hThread = pi.hThread;
        }

        void ReadLoop()
        {
            var buf = new byte[4096];
            var dec = Encoding.UTF8.GetDecoder();
            var chars = new char[8192];
            try
            {
                int n;
                while ((n = output.Read(buf, 0, buf.Length)) > 0)
                {
                    int c = dec.GetChars(buf, 0, n, chars, 0);
                    lock (log)
                    {
                        log.Append(chars, 0, c);
                        if (log.Length > 20000) log.Remove(0, log.Length - 20000);
                    }
                }
            }
            catch { }
        }

        /// <summary>送出文字（像在鍵盤上打字）。</summary>
        public void Send(string text)
        {
            try
            {
                var b = Encoding.UTF8.GetBytes(text);
                input.Write(b, 0, b.Length);
                input.Flush();
            }
            catch { }
        }

        public bool HasExited => hProcess == IntPtr.Zero || WaitForSingleObject(hProcess, 0) == 0;

        public void Dispose()
        {
            try { if (hProcess != IntPtr.Zero && !HasExited) TerminateProcess(hProcess, 0); } catch { }
            try { if (hPC != IntPtr.Zero) ClosePseudoConsole(hPC); } catch { }
            hPC = IntPtr.Zero;
            try { input?.Dispose(); } catch { }
            try { output?.Dispose(); } catch { }
            if (attrList != IntPtr.Zero) { DeleteProcThreadAttributeList(attrList); Marshal.FreeHGlobal(attrList); attrList = IntPtr.Zero; }
            if (hThread != IntPtr.Zero) { CloseHandle(hThread); hThread = IntPtr.Zero; }
            if (hProcess != IntPtr.Zero) { CloseHandle(hProcess); hProcess = IntPtr.Zero; }
        }
    }
}
