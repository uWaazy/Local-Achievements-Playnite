using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace LocalAchievements.Services.NonSteam
{
    internal static class SteamSplashSuppressor
    {
        private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

        [DllImport("user32.dll")]
        private static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);

        [DllImport("user32.dll")]
        private static extern bool IsWindowVisible(IntPtr hWnd);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetClassName(IntPtr hWnd, StringBuilder lpClassName, int nMaxCount);

        [DllImport("user32.dll")]
        private static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);

        [DllImport("user32.dll")]
        private static extern int GetWindowLong(IntPtr hWnd, int nIndex);

        [DllImport("user32.dll")]
        private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

        [StructLayout(LayoutKind.Sequential)]
        private struct RECT
        {
            public int Left;
            public int Top;
            public int Right;
            public int Bottom;
        }

        private const int GwlStyle = -16;
        private const int WsMaximizeBox = 0x00010000;
        private const int SwHide = 0;

        internal static void SuppressBriefly(CancellationToken cancel, int durationMs = 10000)
        {
            Task.Run(() =>
            {
                var sw = Stopwatch.StartNew();
                while (!cancel.IsCancellationRequested && sw.ElapsedMilliseconds < durationMs)
                {
                    try
                    {
                        var steamPids = GetSteamProcessIds();
                        if (steamPids.Count > 0)
                        {
                            HideMatchingLaunchDialogs(steamPids);
                        }
                    }
                    catch { }

                    Thread.Sleep(25);
                }
            }, cancel);
        }

        private static HashSet<uint> GetSteamProcessIds()
        {
            var pids = new HashSet<uint>();
            foreach (string name in new[] { "steamwebhelper", "steam" })
            {
                var list = Process.GetProcessesByName(name);
                foreach (var proc in list)
                {
                    try { pids.Add((uint)proc.Id); }
                    catch { }
                    finally { proc.Dispose(); }
                }
            }
            return pids;
        }

        private static void HideMatchingLaunchDialogs(HashSet<uint> steamPids)
        {
            EnumWindows((hWnd, lParam) =>
            {
                if (!IsWindowVisible(hWnd)) return true;

                GetWindowThreadProcessId(hWnd, out uint pid);
                if (!steamPids.Contains(pid)) return true;

                var cls = new StringBuilder(64);
                GetClassName(hWnd, cls, cls.Capacity);
                if (!string.Equals(cls.ToString(), "SDL_app", StringComparison.OrdinalIgnoreCase))
                    return true;

                int style = GetWindowLong(hWnd, GwlStyle);
                if ((style & WsMaximizeBox) != 0)
                    return true;

                if (!GetWindowRect(hWnd, out RECT rect))
                    return true;

                int width = rect.Right - rect.Left;
                int height = rect.Bottom - rect.Top;

                if (width >= 380 && width <= 700 && height >= 180 && height <= 400)
                {
                    ShowWindow(hWnd, SwHide);
                }

                return true;
            }, IntPtr.Zero);
        }
    }
}
