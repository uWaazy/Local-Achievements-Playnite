using Microsoft.Win32;
using Newtonsoft.Json.Linq;
using Playnite.SDK;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace LocalAchievements.Services
{
    public static class SteamAccount
    {
        private const long SteamId64Base = 76561197960265728L;
        private const string SteamLibraryPluginId = "cb91dfc9-b977-43bf-8e70-55f46e410fab";
        private const string SteamRegistryKey = @"HKEY_CURRENT_USER\Software\Valve\Steam";
        private static readonly object cacheLock = new object();
        private static string cachedId;
        private static string cachedSource;
        private static DateTime cachedAt = DateTime.MinValue;

        private static readonly object pathCacheLock = new object();
        private static string cachedSteamPath;
        private static string cachedSteamPathSource;
        private static DateTime cachedSteamPathAt = DateTime.MinValue;
        private static string lastWarnedInvalidSteamPath;

        public static string ResolveSteamPath()
        {
            return ResolveSteamPath(out _);
        }

        public static string ResolveSteamPath(out string source)
        {
            lock (pathCacheLock)
            {
                if (DateTime.UtcNow - cachedSteamPathAt < TimeSpan.FromSeconds(5))
                {
                    source = cachedSteamPathSource;
                    return cachedSteamPath;
                }

                string rawSteamPath = SafeRegistryString(SteamRegistryKey, "SteamPath");
                string rawSteamExe = SafeRegistryString(SteamRegistryKey, "SteamExe");
                string rawInstallPath32 = SafeRegistryString(@"HKEY_LOCAL_MACHINE\SOFTWARE\WOW6432Node\Valve\Steam", "InstallPath");
                string rawInstallPath64 = SafeRegistryString(@"HKEY_LOCAL_MACHINE\SOFTWARE\Valve\Steam", "InstallPath");
                string rawProtocol = ExtractExeFromCommand(SafeRegistryString(@"HKEY_CLASSES_ROOT\steam\shell\open\command", ""));
                string pfX86 = SafeSpecialSteamFolder(Environment.SpecialFolder.ProgramFilesX86);
                string pf64 = SafeSpecialSteamFolder(Environment.SpecialFolder.ProgramFiles);

                var candidates = new List<KeyValuePair<string, string>>
                {
                    new KeyValuePair<string, string>("SteamPath", rawSteamPath),
                    new KeyValuePair<string, string>("SteamExe", SafeParentDirectory(rawSteamExe)),
                    new KeyValuePair<string, string>("InstallPath", rawInstallPath32),
                    new KeyValuePair<string, string>("InstallPath64", rawInstallPath64),
                    new KeyValuePair<string, string>("Protocol", SafeParentDirectory(rawProtocol)),
                    new KeyValuePair<string, string>("ProgramFilesX86", pfX86),
                    new KeyValuePair<string, string>("ProgramFiles", pf64)
                };

                string resolved = PickValidSteamRoot(candidates, out string resolvedSource);
                string normalizedSteamPath = NormalizeDirectory(rawSteamPath);

                if (!string.IsNullOrWhiteSpace(rawSteamPath))
                {
                    if (resolved != null && !string.Equals(normalizedSteamPath, resolved, StringComparison.OrdinalIgnoreCase))
                    {
                        if (!string.Equals(lastWarnedInvalidSteamPath, rawSteamPath, StringComparison.OrdinalIgnoreCase))
                        {
                            lastWarnedInvalidSteamPath = rawSteamPath;
                            AdvancedLogger.Log($"[WARN] Registry HKCU\\Software\\Valve\\Steam\\SteamPath points to an invalid Steam folder ('{AdvancedLogger.SanitizeText(rawSteamPath)}'); falling back to '{AdvancedLogger.SanitizeText(resolved)}' (source: {resolvedSource}).");
                        }
                    }
                    else if (resolved == null)
                    {
                        if (!string.Equals(lastWarnedInvalidSteamPath, rawSteamPath, StringComparison.OrdinalIgnoreCase))
                        {
                            lastWarnedInvalidSteamPath = rawSteamPath;
                            AdvancedLogger.Log($"[WARN] Registry HKCU\\Software\\Valve\\Steam\\SteamPath points to '{AdvancedLogger.SanitizeText(rawSteamPath)}', where steam.exe was not found, and no fallback Steam installation was detected.");
                        }
                    }
                    else
                    {
                        lastWarnedInvalidSteamPath = null;
                    }
                }

                cachedSteamPath = resolved;
                cachedSteamPathSource = resolvedSource;
                cachedSteamPathAt = DateTime.UtcNow;
                source = resolvedSource;
                return resolved;
            }
        }

        internal static string PickValidSteamRoot(IEnumerable<KeyValuePair<string, string>> candidates, out string source)
        {
            source = "none";
            string bestDir = null;
            string bestSource = "none";
            int bestScore = 0;

            if (candidates == null) return null;

            foreach (var pair in candidates)
            {
                string dir = NormalizeDirectory(pair.Value);
                if (string.IsNullOrEmpty(dir)) continue;

                int score = ScoreSteamRoot(dir);
                if (score > bestScore)
                {
                    bestScore = score;
                    bestDir = dir;
                    bestSource = pair.Key ?? "unknown";
                    if (bestScore >= 3) break;
                }
            }

            source = bestSource;
            return bestDir;
        }

        internal static string ExtractExeFromCommand(string command)
        {
            if (string.IsNullOrWhiteSpace(command)) return null;
            string trimmed = command.Trim();
            if (trimmed.StartsWith("\"", StringComparison.Ordinal))
            {
                int closing = trimmed.IndexOf('"', 1);
                return closing > 1 ? trimmed.Substring(1, closing - 1) : null;
            }
            int exeEnd = trimmed.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
            return exeEnd > 0 ? trimmed.Substring(0, exeEnd + 4) : null;
        }

        private static int ScoreSteamRoot(string dir)
        {
            try
            {
                if (!Directory.Exists(dir) || !File.Exists(Path.Combine(dir, "steam.exe")))
                    return 0;

                string userdata = Path.Combine(dir, "userdata");
                if (Directory.Exists(userdata))
                {
                    foreach (string sub in Directory.GetDirectories(userdata))
                    {
                        string name = Path.GetFileName(sub);
                        if (uint.TryParse(name, out uint id) && id > 0 && Directory.Exists(Path.Combine(sub, "config")))
                            return 3;
                    }
                }

                if (File.Exists(Path.Combine(dir, "steamclient.dll"))
                    || File.Exists(Path.Combine(dir, "steamclient64.dll"))
                    || Directory.Exists(userdata)
                    || Directory.Exists(Path.Combine(dir, "steamapps"))
                    || Directory.Exists(Path.Combine(dir, "config")))
                {
                    return 2;
                }

                return 1;
            }
            catch
            {
                return 0;
            }
        }

        private static string NormalizeDirectory(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return null;
            try
            {
                string cleaned = raw.Trim().Trim('"').Replace('/', Path.DirectorySeparatorChar);
                if (string.IsNullOrWhiteSpace(cleaned)) return null;
                return Path.GetFullPath(cleaned).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            }
            catch
            {
                return null;
            }
        }

        private static string SafeParentDirectory(string filePath)
        {
            if (string.IsNullOrWhiteSpace(filePath)) return null;
            try
            {
                string cleaned = filePath.Trim().Trim('"').Replace('/', Path.DirectorySeparatorChar);
                return Path.GetDirectoryName(cleaned);
            }
            catch
            {
                return null;
            }
        }

        private static string SafeRegistryString(string keyName, string valueName)
        {
            try
            {
                return Registry.GetValue(keyName, valueName, null) as string;
            }
            catch
            {
                return null;
            }
        }

        private static string SafeSpecialSteamFolder(Environment.SpecialFolder folder)
        {
            try
            {
                string basePath = Environment.GetFolderPath(folder);
                return string.IsNullOrWhiteSpace(basePath) ? null : Path.Combine(basePath, "Steam");
            }
            catch
            {
                return null;
            }
        }

        public static string Resolve(IPlayniteAPI api, string steamPath, out string source)
        {
            lock (cacheLock)
            {
                if (DateTime.UtcNow - cachedAt < TimeSpan.FromSeconds(30))
                {
                    source = cachedSource;
                    return cachedId;
                }

                string id = FromPlayniteSettings(api, steamPath);
                source = "playnite-steam-settings";

                if (id == null) { id = FromActiveUser(steamPath); source = "active-user"; }
                if (id == null) { id = FromLoginUsers(steamPath); source = "most-recent-login"; }
                if (id == null) { id = FromSingleFolder(steamPath); source = "single-userdata-folder"; }
                if (id == null) source = "unknown";

                cachedId = id;
                cachedSource = source;
                cachedAt = DateTime.UtcNow;
                return id;
            }
        }

        private static bool Exists(string steamPath, string accountId)
        {
            return !string.IsNullOrEmpty(accountId) && Directory.Exists(Path.Combine(steamPath, "userdata", accountId));
        }

        private static string FromSteamId64(string steamPath, string value)
        {
            if (!long.TryParse(value, out long id64) || id64 <= SteamId64Base) return null;
            string accountId = (id64 - SteamId64Base).ToString();
            return Exists(steamPath, accountId) ? accountId : null;
        }

        private static string FromPlayniteSettings(IPlayniteAPI api, string steamPath)
        {
            try
            {
                string file = Path.Combine(api.Paths.ExtensionsDataPath, SteamLibraryPluginId, "config.json");
                if (!File.Exists(file)) return null;

                var settings = JObject.Parse(File.ReadAllText(file));
                string value = settings["UserId"]?.ToString();
                return FromSteamId64(steamPath, value);
            }
            catch { return null; }
        }

        private static string FromActiveUser(string steamPath)
        {
            try
            {
                object value = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam\ActiveProcess", "ActiveUser", null);
                if (value is int active && active > 0 && Exists(steamPath, active.ToString())) return active.ToString();
            }
            catch { }
            return null;
        }

        private static string FromLoginUsers(string steamPath)
        {
            try
            {
                string file = Path.Combine(steamPath, "config", "loginusers.vdf");
                if (!File.Exists(file)) return null;

                string text;
                using (var fs = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                using (var sr = new StreamReader(fs))
                    text = sr.ReadToEnd();

                var users = VdfText.Find(VdfText.Parse(text), "users");
                if (users == null) return null;

                foreach (var entry in users)
                {
                    var user = entry.Value as System.Collections.Generic.Dictionary<string, object>;
                    if (user != null && VdfText.Value(user, "MostRecent") as string == "1")
                        return FromSteamId64(steamPath, entry.Key);
                }
            }
            catch { }
            return null;
        }

        private static string FromSingleFolder(string steamPath)
        {
            try
            {
                string userdata = Path.Combine(steamPath, "userdata");
                if (!Directory.Exists(userdata)) return null;

                var folders = Directory.GetDirectories(userdata)
                    .Select(Path.GetFileName)
                    .Where(n => long.TryParse(n, out long v) && v > 0)
                    .ToList();

                return folders.Count == 1 ? folders[0] : null;
            }
            catch { return null; }
        }
    }
}
