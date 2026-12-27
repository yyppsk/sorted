using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace Sorted {
    static class Native {
        [DllImport("kernel32.dll", SetLastError = true)] static extern IntPtr OpenProcess(uint access, bool inherit, int pid);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool QueryFullProcessImageNameW(IntPtr h, uint flags, StringBuilder name, ref uint size);
        [DllImport("kernel32.dll", SetLastError = true)] public static extern bool GetNamedPipeClientProcessId(IntPtr pipe, out uint pid);
        [DllImport("kernel32.dll", SetLastError = true)] public static extern bool GetNamedPipeServerProcessId(IntPtr pipe, out uint pid);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern int GetPackagesByPackageFamily(string family, ref uint count, IntPtr names, ref uint length, IntPtr buffer);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern int GetPackagePathByFullName(string fullName, ref uint length, StringBuilder path);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern uint PrivateExtractIconsW(string file, int index, int cx, int cy, IntPtr[] icons, uint[] ids, uint count, uint flags);
        [DllImport("user32.dll")] public static extern bool DestroyIcon(IntPtr icon);
        [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr window);
        [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr window, int command);
        [DllImport("user32.dll")] public static extern int GetSystemMetrics(int index);
        [DllImport("dwmapi.dll")] public static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);

        [DllImport("kernel32.dll")] static extern uint SetThreadExecutionState(uint state);

        /// <summary>The sign-in session a process belongs to, or -1. Session 0 is only for services.</summary>
        public static int Session(int pid) { try { using (var p = Process.GetProcessById(pid)) return p.SessionId; } catch (Exception) { return -1; } }

        /// <summary>Did this process start another program that still runs? When Windows won't say, the answer is yes.</summary>
        public static bool Starts(int pid) {
            try {
                using (var search = new System.Management.ManagementObjectSearcher("SELECT Name FROM Win32_Process WHERE ParentProcessId = " + pid))
                using (var rows = search.Get())
                    foreach (var row in rows) if (!string.Equals(row["Name"] as string, "conhost.exe", StringComparison.OrdinalIgnoreCase)) return true;
                return false;
            } catch (Exception) { return true; }
        }

        /// <summary>Keeps the PC from going to sleep by itself. The screen may still turn off. Always call it from the same thread.</summary>
        public static void StayAwake(bool on) { SetThreadExecutionState(on ? 0x80000001 : 0x80000000); }

        /// <summary>The program a process runs, or null when it is gone or off limits.</summary>
        public static string ProcessPath(int pid) {
            var h = OpenProcess(0x1000, false, pid); // query limited information
            if (h == IntPtr.Zero) return null;
            try {
                var sb = new StringBuilder(1024); uint n = (uint)sb.Capacity;
                return QueryFullProcessImageNameW(h, 0, sb, ref n) ? sb.ToString() : null;
            } finally { CloseHandle(h); }
        }

        /// <summary>Programs running in this user's session. Background services live in another session and don't count.</summary>
        public static List<string> RunningPrograms() {
            var paths = new List<string>();
            int session = Process.GetCurrentProcess().SessionId;
            foreach (var p in Process.GetProcesses()) using (p) {
                try { if (p.SessionId != session) continue; } catch (InvalidOperationException) { continue; }
                var path = ProcessPath(p.Id);
                if (path != null) paths.Add(path);
            }
            return paths;
        }

        /// <summary>
        /// winget inside its protected install folder. The usual "winget" command is found through a folder the user
        /// can write to, so anything running as admin must use this path instead.
        /// </summary>
        public static string ProtectedWinget() {
            const string family = "Microsoft.DesktopAppInstaller_8wekyb3d8bbwe";
            uint count = 0, length = 0;
            GetPackagesByPackageFamily(family, ref count, IntPtr.Zero, ref length, IntPtr.Zero);
            if (count == 0) return null;
            IntPtr names = Marshal.AllocHGlobal((int)count * IntPtr.Size), buffer = Marshal.AllocHGlobal((int)length * 2);
            try {
                if (GetPackagesByPackageFamily(family, ref count, names, ref length, buffer) != 0) return null;
                for (int i = 0; i < count; i++) {
                    uint n = 1024; var sb = new StringBuilder((int)n);
                    if (GetPackagePathByFullName(Marshal.PtrToStringUni(Marshal.ReadIntPtr(names, i * IntPtr.Size)), ref n, sb) != 0) continue;
                    var exe = System.IO.Path.Combine(sb.ToString(), "winget.exe");
                    if (System.IO.File.Exists(exe)) return exe;
                }
                return null;
            } finally { Marshal.FreeHGlobal(names); Marshal.FreeHGlobal(buffer); }
        }
    }
}
