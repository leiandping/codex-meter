using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

// Lightweight Win32-only companion loop run via `CodexMeter.exe --link`.
// Deliberately avoids WinForms/WPF types so background memory stays minimal while Codex is closed.
internal static class LinkWatcher {
    internal const string SingleMutex = @"Local\CodexMeter.38f4.link";
    internal const string StopEventName = @"Local\CodexMeter.38f4.unlink";
    internal const string MeterStopEvent = @"Local\CodexMeter.38f4.quit";

    delegate bool EnumWindowsProc(IntPtr hwnd, IntPtr lParam);
    [DllImport("user32.dll")] static extern bool EnumWindows(EnumWindowsProc cb, IntPtr lParam);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr hwnd);
    [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr hwnd, uint cmd);
    [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr hwnd, int index);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr hwnd, StringBuilder sb, int max);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
    [DllImport("kernel32.dll")] static extern IntPtr OpenProcess(uint access, bool inherit, uint pid);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr handle);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool QueryFullProcessImageName(IntPtr proc, int flags, StringBuilder exe, ref int size);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern int GetPackageFamilyName(IntPtr proc, ref uint len, StringBuilder family);

    static IntPtr lastWindow;
    static uint lastPid;

    static bool Matches(uint pid) {
        IntPtr proc = OpenProcess(0x1000, false, pid); // PROCESS_QUERY_LIMITED_INFORMATION
        if (proc == IntPtr.Zero) return false;
        try {
            var sb = new StringBuilder(2048);
            int size = sb.Capacity;
            if (!QueryFullProcessImageName(proc, 0, sb, ref size)) return false;
            string path = sb.ToString();
            string file = Path.GetFileName(path);
            if (!string.Equals(file, "ChatGPT.exe", StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(file, "Codex.exe", StringComparison.OrdinalIgnoreCase)) {
                return false;
            }
            var fam = new StringBuilder(256);
            uint flen = (uint)fam.Capacity;
            int status = GetPackageFamilyName(proc, ref flen, fam);
            if (status == 0) {
                return string.Equals(fam.ToString(), "OpenAI.Codex_2p2nqsd0c76g0", StringComparison.OrdinalIgnoreCase);
            }
            return path.IndexOf(@"\WindowsApps\OpenAI.Codex_", StringComparison.OrdinalIgnoreCase) >= 0 &&
                   path.IndexOf(@"_2p2nqsd0c76g0\app\", StringComparison.OrdinalIgnoreCase) >= 0;
        } finally {
            CloseHandle(proc);
        }
    }

    static bool Eligible(IntPtr hwnd) {
        if (!IsWindowVisible(hwnd) || GetWindow(hwnd, 4) != IntPtr.Zero) return false; // GW_OWNER = 4
        if ((GetWindowLong(hwnd, -20) & 0x80) != 0) return false; // WS_EX_TOOLWINDOW
        var cls = new StringBuilder(80);
        return GetClassName(hwnd, cls, cls.Capacity) > 0 && cls.ToString() == "Chrome_WidgetWin_1";
    }

    internal static bool Present() {
        uint pid;
        if (lastWindow != IntPtr.Zero && Eligible(lastWindow)) {
            GetWindowThreadProcessId(lastWindow, out pid);
            if (pid == lastPid) return true;
        }
        lastWindow = IntPtr.Zero;
        EnumWindows((hwnd, _) => {
            if (!Eligible(hwnd)) return true;
            uint p;
            GetWindowThreadProcessId(hwnd, out p);
            if (!Matches(p)) return true;
            lastWindow = hwnd;
            lastPid = p;
            return false;
        }, IntPtr.Zero);
        return lastWindow != IntPtr.Zero;
    }

    static bool MeterRunning() {
        EventWaitHandle h;
        if (!EventWaitHandle.TryOpenExisting(MeterStopEvent, out h)) return false;
        h.Dispose();
        return true;
    }

    static void RequestMeterExit() {
        EventWaitHandle h;
        if (EventWaitHandle.TryOpenExisting(MeterStopEvent, out h)) {
            using (h) { h.Set(); }
        }
    }

    static bool StartMeter(string exePath) {
        try {
            var psi = new ProcessStartInfo(exePath) {
                WorkingDirectory = Path.GetDirectoryName(exePath),
                UseShellExecute = false
            };
            using (var p = Process.Start(psi)) { return p != null; }
        } catch {
            return false;
        }
    }

    internal static int StopExisting() {
        EventWaitHandle e;
        if (EventWaitHandle.TryOpenExisting(StopEventName, out e)) {
            using (e) { e.Set(); }
        }
        return 0;
    }

    internal static int Run(string exePath) {
        if (string.IsNullOrEmpty(exePath) || !File.Exists(exePath)) return 4;
        bool created;
        using (var once = new Mutex(true, SingleMutex, out created)) {
            if (!created) return 0;
            using (var stop = new EventWaitHandle(false, EventResetMode.ManualReset, StopEventName)) {
                bool active = false;
                int missing = 0;
                int wait = 850;
                do {
                    bool visible = Present();
                    wait = 850;
                    if (visible) {
                        missing = 0;
                        if (!active) {
                            active = MeterRunning() || StartMeter(exePath);
                            if (!active) wait = 4000;
                        }
                    } else if (active) {
                        if (++missing >= 2) {
                            RequestMeterExit();
                            active = false;
                            missing = 0;
                        } else {
                            wait = 450;
                        }
                    }
                } while (!stop.WaitOne(wait));
            }
            GC.KeepAlive(once);
        }
        return 0;
    }
}
