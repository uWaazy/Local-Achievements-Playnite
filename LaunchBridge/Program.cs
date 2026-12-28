using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

namespace LocalAchievements.LaunchBridge
{
    internal static class Program
    {
        private const string PluginId = "a1b2c3d4-e5f6-7890-1234-567890abcdef";
        private const int DefaultTtlSeconds = 30;

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern IntPtr OpenProcess(uint access, bool inheritHandle, int processId);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool QueryFullProcessImageName(IntPtr hProcess, int dwFlags, StringBuilder lpExeName, ref int lpdwSize);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool CloseHandle(IntPtr hObject);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern IntPtr CreateToolhelp32Snapshot(uint dwFlags, uint th32ProcessID);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool Process32First(IntPtr hSnapshot, ref PROCESSENTRY32 lppe);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool Process32Next(IntPtr hSnapshot, ref PROCESSENTRY32 lppe);

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
        private struct PROCESSENTRY32
        {
            public uint dwSize;
            public uint cntUsage;
            public uint th32ProcessID;
            public IntPtr th32DefaultHeapID;
            public uint th32ModuleID;
            public uint cntThreads;
            public uint th32ParentProcessID;
            public int pcPriClassBase;
            public uint dwFlags;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
            public string szExeFile;
        }

        private const uint Th32csSnapProcess = 0x00000002;
        private const uint ProcessQueryLimitedInformation = 0x1000;

        [STAThread]
        private static int Main(string[] args)
        {
            if (!TryParseArgs(args, out Guid gameId, out string storeFolder))
                return 1;

            if (string.IsNullOrWhiteSpace(storeFolder))
            {
                storeFolder = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                    "Playnite", "ExtensionsData", PluginId, "NonSteam");
            }

            if (!ResolveTarget(storeFolder, gameId, out string exe, out string targetArgs, out string workingDir, out string trackingPath))
                return 2;

            var startInfo = new ProcessStartInfo
            {
                FileName = exe,
                Arguments = targetArgs ?? "",
                WorkingDirectory = !string.IsNullOrWhiteSpace(workingDir) && Directory.Exists(workingDir)
                    ? workingDir
                    : Path.GetDirectoryName(exe),
                UseShellExecute = false
            };

            Process proc;
            try
            {
                proc = Process.Start(startInfo);
            }
            catch
            {
                startInfo.UseShellExecute = true;
                try { proc = Process.Start(startInfo); }
                catch { return 3; }
            }

            if (proc == null) return 0;

            var trackedPids = new HashSet<int> { proc.Id };
            using (proc)
            {
                while (!proc.HasExited)
                {
                    CollectDescendants(trackedPids);
                    Thread.Sleep(500);
                }
            }

            string watchDir = !string.IsNullOrWhiteSpace(trackingPath) && Directory.Exists(trackingPath)
                ? trackingPath
                : Path.GetDirectoryName(exe);

            WaitForTrackedProcesses(watchDir, trackedPids);
            return 0;
        }

        private static bool TryParseArgs(string[] args, out Guid gameId, out string storeFolder)
        {
            gameId = Guid.Empty;
            storeFolder = null;
            if (args == null) return false;

            for (int i = 0; i < args.Length; i++)
            {
                if (string.Equals(args[i], "--game", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                {
                    Guid.TryParse(args[++i], out gameId);
                }
                else if (string.Equals(args[i], "--store", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                {
                    storeFolder = args[++i].Trim().Trim('"');
                }
            }

            return gameId != Guid.Empty;
        }

        private static bool ResolveTarget(string storeFolder, Guid gameId, out string exe, out string args, out string workingDir, out string trackingPath)
        {
            exe = null;
            args = "";
            workingDir = null;
            trackingPath = null;

            var serializer = new JavaScriptSerializer { MaxJsonLength = 4 * 1024 * 1024 };
            string pendingFile = Path.Combine(storeFolder, "pending-launch", gameId.ToString("D") + ".json");

            if (File.Exists(pendingFile))
            {
                Dictionary<string, object> pending = null;
                try
                {
                    pending = serializer.Deserialize<Dictionary<string, object>>(File.ReadAllText(pendingFile, Encoding.UTF8));
                }
                catch { }
                finally
                {
                    try { File.Delete(pendingFile); } catch { }
                }

                if (pending != null
                    && Guid.TryParse(GetString(pending, "Game"), out Guid pendingGame)
                    && pendingGame == gameId)
                {
                    string pendingExe = GetString(pending, "Exe");
                    int ttl = GetInt(pending, "TtlSeconds", DefaultTtlSeconds);
                    DateTime createdUtc = GetUtcDate(pending, "CreatedUtc");
                    double age = (DateTime.UtcNow - createdUtc).TotalSeconds;

                    if (!string.IsNullOrWhiteSpace(pendingExe) && File.Exists(pendingExe) && age >= -5.0 && age <= ttl)
                    {
                        exe = pendingExe;
                        args = GetString(pending, "Args") ?? "";
                        workingDir = GetString(pending, "WorkingDir");
                        trackingPath = GetString(pending, "TrackingPath");
                        return true;
                    }
                }
            }

            string linkFile = Path.Combine(storeFolder, gameId.ToString("D") + ".json");
            if (!File.Exists(linkFile)) return false;

            try
            {
                var link = serializer.Deserialize<Dictionary<string, object>>(File.ReadAllText(linkFile, Encoding.UTF8));
                if (link == null) return false;
                if (!Guid.TryParse(GetString(link, "Game"), out Guid linkGame) || linkGame != gameId) return false;

                string linkExe = GetString(link, "Exe");
                if (string.IsNullOrWhiteSpace(linkExe) || !File.Exists(linkExe)) return false;

                exe = linkExe;
                args = GetString(link, "Args") ?? "";
                workingDir = GetString(link, "Directory");
                if (link.TryGetValue("Managed", out object managedObj) && managedObj is Dictionary<string, object> managed)
                    trackingPath = GetString(managed, "TrackingPath");
                return true;
            }
            catch
            {
                return false;
            }
        }

        private static void CollectDescendants(HashSet<int> trackedPids)
        {
            IntPtr snap = CreateToolhelp32Snapshot(Th32csSnapProcess, 0);
            if (snap == IntPtr.Zero || snap == new IntPtr(-1)) return;

            try
            {
                var links = new List<KeyValuePair<int, int>>();
                var entry = new PROCESSENTRY32 { dwSize = (uint)Marshal.SizeOf(typeof(PROCESSENTRY32)) };
                if (Process32First(snap, ref entry))
                {
                    do
                    {
                        links.Add(new KeyValuePair<int, int>((int)entry.th32ProcessID, (int)entry.th32ParentProcessID));
                    }
                    while (Process32Next(snap, ref entry));
                }

                bool added;
                do
                {
                    added = false;
                    foreach (var pair in links)
                    {
                        if (trackedPids.Contains(pair.Value) && trackedPids.Add(pair.Key))
                            added = true;
                    }
                }
                while (added);
            }
            finally
            {
                CloseHandle(snap);
            }
        }

        private static bool HasAnyAlivePid(HashSet<int> trackedPids, int selfPid)
        {
            foreach (int pid in trackedPids.ToList())
            {
                if (pid == selfPid) continue;
                try
                {
                    using (var p = Process.GetProcessById(pid))
                    {
                        if (!p.HasExited) return true;
                    }
                }
                catch { }
            }
            return false;
        }

        private static void WaitForTrackedProcesses(string watchDir, HashSet<int> trackedPids)
        {
            string normalizedWatch = !string.IsNullOrWhiteSpace(watchDir) && Directory.Exists(watchDir)
                ? Path.GetFullPath(watchDir).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar
                : null;
            int myPid = Process.GetCurrentProcess().Id;

            Thread.Sleep(1500);

            while (true)
            {
                CollectDescendants(trackedPids);
                bool childAlive = HasAnyAlivePid(trackedPids, myPid);
                bool dirAlive = normalizedWatch != null && HasRunningProcessInDir(normalizedWatch, myPid);
                if (!childAlive && !dirAlive) break;
                Thread.Sleep(1000);
            }
        }

        private static bool HasRunningProcessInDir(string normalizedDirWithSlash, int selfPid)
        {
            Process[] processes;
            try { processes = Process.GetProcesses(); }
            catch { return false; }

            try
            {
                foreach (var p in processes)
                {
                    if (p.Id == selfPid) continue;
                    string path = TryGetProcessPath(p.Id);
                    if (string.IsNullOrEmpty(path)) continue;
                    if (path.StartsWith(normalizedDirWithSlash, StringComparison.OrdinalIgnoreCase))
                        return true;
                }
                return false;
            }
            finally
            {
                foreach (var p in processes)
                {
                    try { p.Dispose(); } catch { }
                }
            }
        }

        private static string TryGetProcessPath(int pid)
        {
            IntPtr handle = OpenProcess(ProcessQueryLimitedInformation, false, pid);
            if (handle == IntPtr.Zero) return null;
            try
            {
                var sb = new StringBuilder(1024);
                int size = sb.Capacity;
                return QueryFullProcessImageName(handle, 0, sb, ref size) ? sb.ToString(0, size) : null;
            }
            finally
            {
                CloseHandle(handle);
            }
        }

        private static string GetString(Dictionary<string, object> map, string key)
        {
            return map.TryGetValue(key, out object v) ? v as string : null;
        }

        private static int GetInt(Dictionary<string, object> map, string key, int fallback)
        {
            if (!map.TryGetValue(key, out object v) || v == null) return fallback;
            try { return Convert.ToInt32(v); } catch { return fallback; }
        }

        private static DateTime GetUtcDate(Dictionary<string, object> map, string key)
        {
            if (!map.TryGetValue(key, out object v) || v == null) return DateTime.MinValue;
            if (v is DateTime dt) return dt.Kind == DateTimeKind.Utc ? dt : dt.ToUniversalTime();
            if (v is string s && DateTime.TryParse(s, null, System.Globalization.DateTimeStyles.RoundtripKind, out DateTime parsed))
                return parsed.Kind == DateTimeKind.Utc ? parsed : parsed.ToUniversalTime();
            return DateTime.MinValue;
        }
    }
}
