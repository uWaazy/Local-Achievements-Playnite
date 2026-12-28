using Newtonsoft.Json;
using System;
using System.IO;
using System.Text;

namespace LocalAchievements.Services.NonSteam
{
    internal sealed class PendingLaunch
    {
        public Guid Game { get; set; }
        public string Exe { get; set; }
        public string Args { get; set; }
        public string WorkingDir { get; set; }
        public string TrackingPath { get; set; }
        public DateTime CreatedUtc { get; set; }
        public int TtlSeconds { get; set; }
    }

    internal sealed class BridgeTarget
    {
        public string Exe { get; set; }
        public string Args { get; set; }
        public string WorkingDir { get; set; }
        public string TrackingPath { get; set; }
        public bool FromPending { get; set; }
    }

    internal static class LaunchBridge
    {
        internal const string ExeName = "LocalAchievements.LaunchBridge.exe";
        internal const int DefaultTtlSeconds = 30;

        internal static string ExePath()
        {
            string dir = Path.GetDirectoryName(typeof(LaunchBridge).Assembly.Location);
            return string.IsNullOrEmpty(dir) ? ExeName : Path.Combine(dir, ExeName);
        }

        internal static string BuildArgs(Guid gameId, string nonSteamFolder)
        {
            return $"--game {gameId:D} --store \"{nonSteamFolder}\"";
        }

        internal static string PendingPath(string nonSteamFolder, Guid gameId)
        {
            return Path.Combine(nonSteamFolder, "pending-launch", gameId.ToString("D") + ".json");
        }

        internal static void WritePending(string nonSteamFolder, Guid gameId, Launch launch, int ttlSeconds = DefaultTtlSeconds)
        {
            if (launch == null || string.IsNullOrWhiteSpace(nonSteamFolder)) return;

            string path = PendingPath(nonSteamFolder, gameId);
            string dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

            var payload = new PendingLaunch
            {
                Game = gameId,
                Exe = launch.Exe,
                Args = launch.Args ?? "",
                WorkingDir = launch.Directory,
                TrackingPath = launch.Watch,
                CreatedUtc = DateTime.UtcNow,
                TtlSeconds = ttlSeconds > 0 ? ttlSeconds : DefaultTtlSeconds
            };

            string temp = path + ".tmp";
            File.WriteAllText(temp, JsonConvert.SerializeObject(payload, Formatting.Indented), new UTF8Encoding(false));
            if (File.Exists(path)) File.Delete(path);
            File.Move(temp, path);
        }

        internal static BridgeTarget ConsumeOrFallback(string nonSteamFolder, Guid gameId, DateTime? nowUtc = null)
        {
            DateTime now = nowUtc ?? DateTime.UtcNow;
            string pendingFile = PendingPath(nonSteamFolder, gameId);

            if (File.Exists(pendingFile))
            {
                PendingLaunch pending = null;
                try
                {
                    pending = JsonConvert.DeserializeObject<PendingLaunch>(File.ReadAllText(pendingFile, Encoding.UTF8));
                }
                catch { }
                finally
                {
                    try { File.Delete(pendingFile); } catch { }
                }

                if (pending != null
                    && pending.Game == gameId
                    && !string.IsNullOrWhiteSpace(pending.Exe)
                    && File.Exists(pending.Exe))
                {
                    int ttl = pending.TtlSeconds > 0 ? pending.TtlSeconds : DefaultTtlSeconds;
                    double age = (now - pending.CreatedUtc).TotalSeconds;
                    if (age >= -5.0 && age <= ttl)
                    {
                        return new BridgeTarget
                        {
                            Exe = pending.Exe,
                            Args = pending.Args ?? "",
                            WorkingDir = !string.IsNullOrWhiteSpace(pending.WorkingDir) && Directory.Exists(pending.WorkingDir)
                                ? pending.WorkingDir
                                : Path.GetDirectoryName(pending.Exe),
                            TrackingPath = !string.IsNullOrWhiteSpace(pending.TrackingPath) && Directory.Exists(pending.TrackingPath)
                                ? pending.TrackingPath
                                : Path.GetDirectoryName(pending.Exe),
                            FromPending = true
                        };
                    }
                }
            }

            string linkFile = Path.Combine(nonSteamFolder, gameId.ToString("D") + ".json");
            if (!File.Exists(linkFile)) return null;

            var link = JsonConvert.DeserializeObject<Link>(File.ReadAllText(linkFile, Encoding.UTF8));
            if (link == null || link.Game != gameId || string.IsNullOrWhiteSpace(link.Exe) || !File.Exists(link.Exe))
                return null;

            string fallbackDir = !string.IsNullOrWhiteSpace(link.Directory) && Directory.Exists(link.Directory)
                ? link.Directory
                : Path.GetDirectoryName(link.Exe);

            string fallbackWatch = link.Managed != null && !string.IsNullOrWhiteSpace(link.Managed.TrackingPath) && Directory.Exists(link.Managed.TrackingPath)
                ? link.Managed.TrackingPath
                : fallbackDir;

            return new BridgeTarget
            {
                Exe = link.Exe,
                Args = link.Args ?? "",
                WorkingDir = fallbackDir,
                TrackingPath = fallbackWatch,
                FromPending = false
            };
        }
    }
}
