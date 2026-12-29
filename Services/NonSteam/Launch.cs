using Playnite.SDK;
using Playnite.SDK.Models;
using Playnite.SDK.Plugins;
using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using static LocalAchievements.Services.NonSteam.Messages;

namespace LocalAchievements.Services.NonSteam
{
    internal sealed class Link
    {
        public Guid Game;
        public uint Account;
        public string Root;
        public uint Id;
        public ulong GameId => ShortcutFile.GameId(Id);
        public string Exe;
        public string Args;
        public string Directory;
        public GameAction Original;
        public GameAction Managed;
        public GameAction Repaired;
        public List<GameAction> SuspendedActions;
        public bool? LibraryActionEnabled;
        public bool CustomSource;
        public bool? PlayViaSteam;
        public bool RouteExtraActions;
        public string BridgeExe;
        public string BridgeArgs;
        public bool Record;
        public bool ImportHigher;
        public Dictionary<string, string> ArtHashes = new Dictionary<string, string>();
        public bool Snapshot;
        public ulong? ExportedMinutes;
        public ulong? OriginalMinutes;

        [Newtonsoft.Json.JsonIgnore]
        public string ShortcutExe => RouteExtraActions && !string.IsNullOrEmpty(BridgeExe) ? BridgeExe : Exe;

        [Newtonsoft.Json.JsonIgnore]
        public string ShortcutArgs => RouteExtraActions && !string.IsNullOrEmpty(BridgeExe) ? (BridgeArgs ?? "") : Args;
    }

    internal sealed class Launch
    {
        internal GameAction Original;
        internal bool LibraryAction;
        internal bool CustomSelection;
        internal string Exe;
        internal string Args;
        internal string Directory;
        internal string Watch;
        internal int Delay;
        public override string ToString() => Original.Name + " · " + Exe;

        internal static Launch Resolve(IPlayniteAPI api, Game game, GameAction source)
        {
            var action = api.ExpandGameVariables(game, source.GetCopy());
            string install = string.IsNullOrWhiteSpace(game.InstallDirectory) ? "" : api.ExpandGameVariables(game, game.InstallDirectory);
            return Resolve(action, source, install);
        }

        internal static Launch Resolve(GameAction action, GameAction source, string install)
        {
            if (action.Type == GameActionType.URL)
            {
                string command = Registry.GetValue(@"HKEY_CLASSES_ROOT\com.epicgames.launcher\shell\open\command", "", null) as string;
                return ResolveEpicUrl(action, source, install, command);
            }
            Require(action.Type == GameActionType.File, "ActionError");
            string work = (action.WorkingDir ?? "").Trim().Trim('"');
            if (work.Length > 0) work = Absolute(work, install);
            string exe = Absolute((action.Path ?? "").Trim().Trim('"'), work.Length > 0 ? work : install);
            string args = action.Arguments ?? "";
            Require(File.Exists(exe) && exe.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) &&
                !Regex.IsMatch(Path.GetFileName(exe), @"^(steam|playnite(\..*)?)\.exe$", RegexOptions.IgnoreCase) &&
                !Regex.IsMatch(args, @"(steam|playnite)://|\{[a-zA-Z]\w*\}", RegexOptions.IgnoreCase), "ActionError");
            if (work.Length == 0) work = Path.GetDirectoryName(exe);
            Require(System.IO.Directory.Exists(work), "ActionError");
            string watch = action.TrackingMode == TrackingMode.Directory && !string.IsNullOrWhiteSpace(action.TrackingPath)
                ? Absolute(action.TrackingPath, install) : Path.GetDirectoryName(exe);
            return new Launch { Original = source, Exe = exe, Args = args, Directory = work, Watch = watch,
                Delay = action.InitialTrackingDelay > 0 ? action.InitialTrackingDelay : 5000 };
        }

        internal static Launch ResolveEpicUrl(GameAction action, GameAction source, string install, string command)
        {
            Require(Uri.TryCreate(action.Path, UriKind.Absolute, out var uri) &&
                uri.Scheme == "com.epicgames.launcher" && uri.Host == "apps" &&
                uri.AbsolutePath.Length > 1 && !action.Path.Contains("\"") &&
                !action.Path.Any(char.IsWhiteSpace), "ActionError");
            var handler = Regex.Match(command ?? "", "^\\s*\"([^\"]+\\.exe)\"\\s+\"%1\"\\s*$", RegexOptions.IgnoreCase);
            Require(handler.Success && Path.GetFileName(handler.Groups[1].Value).Equals("EpicGamesLauncher.exe", StringComparison.OrdinalIgnoreCase), "ActionError");
            Require(System.IO.Directory.Exists(install) && Path.GetFullPath(install) != Path.GetPathRoot(install), "TrackingError");
            var file = action.GetCopy();
            file.Type = GameActionType.File;
            file.Path = handler.Groups[1].Value;
            file.Arguments = "\"" + action.Path + "\"";
            file.WorkingDir = Path.GetDirectoryName(file.Path);
            file.TrackingMode = TrackingMode.Directory;
            file.TrackingPath = install;
            return Resolve(file, source, install);
        }

        internal static Launch ResolveController(IPlayniteAPI api, Game game, AutomaticPlayController controller)
        {
            var source = new GameAction
            {
                Name = controller.Name,
                Type = controller.Type == AutomaticPlayActionType.Url ? GameActionType.URL : GameActionType.File,
                Path = controller.Path,
                Arguments = controller.Arguments,
                WorkingDir = controller.WorkingDir,
                TrackingMode = controller.TrackingMode,
                TrackingPath = controller.TrackingPath,
                InitialTrackingDelay = controller.InitialTrackingDelay,
                TrackingFrequency = controller.TrackingFrequency,
                IsPlayAction = true
            };
            var launch = Resolve(api, game, source);
            launch.LibraryAction = true;
            return launch;
        }

        private static string Absolute(string path, string parent)
        {
            Require(!string.IsNullOrWhiteSpace(path), "ActionError");
            if (!Path.IsPathRooted(path)) path = Path.Combine(parent ?? "", path);
            Require(Regex.IsMatch(path, @"^[a-zA-Z]:[\\/]"), "ActionError");
            return Path.GetFullPath(path);
        }

        internal static bool IsProtectedStorePath(string path) =>
            !string.IsNullOrWhiteSpace(path) &&
            (path.IndexOf("\\XboxGames\\", StringComparison.OrdinalIgnoreCase) >= 0 ||
             path.IndexOf("\\WindowsApps\\", StringComparison.OrdinalIgnoreCase) >= 0);

        internal static Tuple<string, string> ResolveShortcutLink(string lnkPath)
        {
            if (string.IsNullOrWhiteSpace(lnkPath) || !File.Exists(lnkPath)) return null;
            try
            {
                var shellType = Type.GetTypeFromProgID("WScript.Shell");
                if (shellType == null) return null;
                object shell = Activator.CreateInstance(shellType);
                try
                {
                    object shortcut = shellType.InvokeMember("CreateShortcut",
                        System.Reflection.BindingFlags.InvokeMethod, null, shell, new object[] { lnkPath });
                    if (shortcut == null) return null;
                    try
                    {
                        var scType = shortcut.GetType();
                        string target = scType.InvokeMember("TargetPath",
                            System.Reflection.BindingFlags.GetProperty, null, shortcut, null) as string;
                        string args = scType.InvokeMember("Arguments",
                            System.Reflection.BindingFlags.GetProperty, null, shortcut, null) as string;
                        if (string.IsNullOrWhiteSpace(target)) return null;
                        return Tuple.Create(target.Trim().Trim('"'), args ?? "");
                    }
                    finally
                    {
                        if (System.Runtime.InteropServices.Marshal.IsComObject(shortcut))
                            System.Runtime.InteropServices.Marshal.ReleaseComObject(shortcut);
                    }
                }
                finally
                {
                    if (System.Runtime.InteropServices.Marshal.IsComObject(shell))
                        System.Runtime.InteropServices.Marshal.ReleaseComObject(shell);
                }
            }
            catch (Exception ex)
            {
                AdvancedLogger.Log("[NonSteam] ResolveShortcutLink: " + AdvancedLogger.FormatException(ex));
                return null;
            }
        }

        private static readonly Regex IgnoredExePattern = new Regex(
            @"^(unins\d*|uninstall|crash|crashreport|ueprereq|vc_redist|dxsetup|dotnet|directx|steam|playnite|battleye|beclient|easyanticheat|eac_|redist|setup|updater|install)",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        internal static List<Launch> DiscoverInstallExecutables(IPlayniteAPI api, Game game, IEnumerable<Launch> existing)
        {
            var found = new List<Launch>();
            if (game == null || string.IsNullOrWhiteSpace(game.InstallDirectory)) return found;
            string install;
            try { install = api.ExpandGameVariables(game, game.InstallDirectory); }
            catch { install = game.InstallDirectory; }
            if (string.IsNullOrWhiteSpace(install) || !System.IO.Directory.Exists(install)) return found;

            var seen = new HashSet<string>(
                (existing ?? Enumerable.Empty<Launch>()).Where(a => !string.IsNullOrWhiteSpace(a.Exe)).Select(a => a.Exe),
                StringComparer.OrdinalIgnoreCase);

            var dirs = new List<string> { install };
            string contentDir = Path.Combine(install, "Content");
            if (System.IO.Directory.Exists(contentDir)) dirs.Insert(0, contentDir);

            var candidates = new List<string>();
            foreach (var dir in dirs)
            {
                try
                {
                    foreach (var exe in System.IO.Directory.EnumerateFiles(dir, "*.exe", SearchOption.TopDirectoryOnly))
                    {
                        string fileName = Path.GetFileName(exe);
                        if (string.IsNullOrWhiteSpace(fileName)) continue;
                        if (IgnoredExePattern.IsMatch(fileName)) continue;
                        if (seen.Add(exe)) candidates.Add(exe);
                    }
                }
                catch (Exception ex)
                {
                    AdvancedLogger.Log("[NonSteam] DiscoverInstallExecutables: " + AdvancedLogger.FormatException(ex));
                }
            }

            string normalizedGame = Regex.Replace(game.Name ?? "", @"[^a-zA-Z0-9]", "").ToLowerInvariant();
            var ranked = candidates
                .OrderByDescending(p => Path.GetFileName(p).Equals("gamelaunchhelper.exe", StringComparison.OrdinalIgnoreCase) ? 100 : 0)
                .ThenByDescending(p =>
                {
                    string stem = Regex.Replace(Path.GetFileNameWithoutExtension(p) ?? "", @"[^a-zA-Z0-9]", "").ToLowerInvariant();
                    if (stem.EndsWith("be") && !normalizedGame.EndsWith("be")) return -5;
                    if (normalizedGame.Length >= 3 && (stem.Contains(normalizedGame) || normalizedGame.Contains(stem))) return 50;
                    return 0;
                })
                .ThenBy(p => Path.GetFileName(p).Length)
                .Take(6);

            foreach (var exe in ranked)
            {
                try
                {
                    string fileName = Path.GetFileName(exe);
                    bool isHelper = fileName.Equals("gamelaunchhelper.exe", StringComparison.OrdinalIgnoreCase);
                    string label = isHelper ? fileName + " (Xbox / Auto)" : fileName + " (Auto)";
                    var source = new GameAction
                    {
                        Name = label,
                        Type = GameActionType.File,
                        Path = exe,
                        WorkingDir = Path.GetDirectoryName(exe),
                        IsPlayAction = false
                    };
                    var launch = Resolve(source, source, install);
                    launch.CustomSelection = true;
                    found.Add(launch);
                }
                catch (Exception ex)
                {
                    AdvancedLogger.Log("[NonSteam] Discover candidate: " + AdvancedLogger.FormatException(ex));
                }
            }
            return found;
        }

        internal bool Matches(ShortcutFile.Node node) =>
            string.Equals(node.Text("Exe").Trim('"'), Exe, StringComparison.OrdinalIgnoreCase)
            && node.Text("LaunchOptions") == Args;

        internal void Write(ShortcutFile.Node node, string name)
        {
            node.Set("AppName", name);
            node.Set("Exe", "\"" + Exe + "\"");
            node.Set("StartDir", "\"" + Directory + "\"");
            node.Set("LaunchOptions", Args);
        }

        internal void WriteBridge(ShortcutFile.Node node, string name, string bridgeExe, string bridgeArgs)
        {
            node.Set("AppName", name);
            node.Set("Exe", "\"" + bridgeExe + "\"");
            node.Set("StartDir", "\"" + Directory + "\"");
            node.Set("LaunchOptions", bridgeArgs ?? "");
        }

        internal static bool Valid(GameAction action, uint id) =>
            action != null && action.Type == GameActionType.URL && action.IsPlayAction &&
            action.Path == ShortcutFile.Url(id) && Uri.TryCreate(action.Path, UriKind.Absolute, out var uri)
            && uri.Scheme == "steam" && uri.Host == "rungameid" && action.TrackingMode == TrackingMode.Directory
            && System.IO.Directory.Exists(action.TrackingPath);

        internal GameAction Build(uint id, string name)
        {
            Require(System.IO.Directory.Exists(Watch) && Path.IsPathRooted(Watch) &&
                Path.GetFullPath(Watch) != Path.GetPathRoot(Watch) && Delay >= 0 && Delay <= 120000, "TrackingError");
            var action = new GameAction
            {
                Name = name, Path = ShortcutFile.Url(id), Type = GameActionType.URL, IsPlayAction = true,
                TrackingMode = TrackingMode.Directory, TrackingPath = Path.GetFullPath(Watch),
                InitialTrackingDelay = Delay, TrackingFrequency = Original.TrackingFrequency > 0 ? Original.TrackingFrequency : 2000
            };
            Require(Valid(action, id), "ActionError");
            return action;
        }
    }
}
