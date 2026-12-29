using Newtonsoft.Json.Linq;
using Playnite.SDK;
using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using static LocalAchievements.Services.NonSteam.Messages;

namespace LocalAchievements.Services.NonSteam
{
    internal static class MillenniumAddon
    {
        internal const string Id = "dev.uwaazy.localachievements";
        internal const string BundledVersion = "0.2.3";
        private const string InstallerPage = "https://github.com/SteamClientHomebrew/Millennium/releases/latest";
        private static bool busy;

        internal enum AddonState { NotInstalled, UpToDate, UpdateAvailable }

        internal static AddonState GetState()
        {
            try
            {
                var target = SteamTarget.Detect();
                if (!Installed(target.Root)) return AddonState.NotInstalled;
                string destination = Path.Combine(target.Root, "millennium", "plugins", Id + ".star");
                if (!File.Exists(destination)) return AddonState.NotInstalled;
                var bundled = BundledPackage();
                if (bundled == null || bundled.Length == 0) return AddonState.UpToDate;
                var current = File.ReadAllBytes(destination);
                return (current.Length != bundled.Length || !current.SequenceEqual(bundled))
                    ? AddonState.UpdateAvailable
                    : AddonState.UpToDate;
            }
            catch
            {
                return AddonState.NotInstalled;
            }
        }

        internal static bool NeedsUpdate() => GetState() == AddonState.UpdateAvailable;

        internal static string GetActionLabel()
        {
            switch (GetState())
            {
                case AddonState.UpdateAvailable:
                    return string.Format(T("AddonButtonUpdate"), BundledVersion);
                case AddonState.UpToDate:
                    return string.Format(T("AddonButtonInstalled"), BundledVersion);
                default:
                    return T("AddonButtonOptional");
            }
        }

        internal static async void Manage(IPlayniteAPI api, Action onInstalled = null)
        {
            if (busy) return;
            busy = true;
            try
            {
                var target = await Task.Run(SteamTarget.Detect);
                if (!Installed(target.Root))
                {
                    if (api.Dialogs.ShowMessage(T("AddonHostConfirm"), T("ManageAddon"), MessageBoxButton.YesNo) == MessageBoxResult.Yes)
                        using (Process.Start(new ProcessStartInfo(InstallerPage) { UseShellExecute = true })) { }
                    return;
                }
                var bytes = BundledPackage();
                Require(bytes != null, "AddonMissing");
                if (api.Dialogs.ShowMessage(T("AddonInstallConfirm"), T("ManageAddon"), MessageBoxButton.YesNo) != MessageBoxResult.Yes) return;
                await Task.Run(() =>
                {
                    Install(target, bytes);
                    onInstalled?.Invoke();
                });
                api.Dialogs.ShowMessage(T("AddonInstalled"), T("ManageAddon"));
            }
            catch (Exception ex)
            {
                AdvancedLogger.Log("[NonSteam] Addon: " + AdvancedLogger.FormatException(ex));
                api.Dialogs.ShowErrorMessage(ex is InvalidOperationException ? ex.Message : T("AddonFailed"), T("ManageAddon"));
            }
            finally { busy = false; }
        }

        internal static bool Installed(string root)
        {
            return File.Exists(Path.Combine(root, "millennium", "lib", "millennium.dll")) &&
                File.Exists(Path.Combine(root, "millennium", "bin", "millennium.luavm64.exe"));
        }

        internal static byte[] BundledPackage()
        {
            using (var stream = typeof(MillenniumAddon).Assembly.GetManifestResourceStream("LocalAchievements.MillenniumAddon"))
            {
                if (stream == null) return null;
                using (var output = new MemoryStream())
                {
                    stream.CopyTo(output);
                    return output.ToArray();
                }
            }
        }

        internal static byte[] Enable(byte[] settings)
        {
            var config = JObject.Parse(ShortcutFile.Utf8.GetString(settings));
            if (config["plugins"] == null) config["plugins"] = new JObject();
            var plugins = config["plugins"] as JObject;
            Require(plugins != null, "AddonFailed");
            if (plugins["enabledPlugins"] == null) plugins["enabledPlugins"] = new JArray();
            var enabled = plugins["enabledPlugins"] as JArray;
            Require(enabled != null && enabled.All(item => item.Type == JTokenType.String), "AddonFailed");
            if (!enabled.Any(item => (string)item == Id)) enabled.Add(Id);
            return ProgressStore.Json(config);
        }

        internal static void Install(SteamTarget target, byte[] package)
        {
            Require(package != null && package.Length > 0 && Installed(target.Root), "AddonMissing");
            var version = FileVersionInfo.GetVersionInfo(Path.Combine(target.Root, "millennium", "bin", "millennium.luavm64.exe")).ProductVersion;
            Require(Version.TryParse((version ?? "").TrimStart('v'), out var parsed) && parsed.Major == 3 && parsed.Minor >= 7, "AddonVersion");
            string basePath = Path.Combine(target.Root, "millennium");
            string config = Path.Combine(basePath, "config", "config.json");
            string destination = Path.Combine(basePath, "plugins", Id + ".star");
            bool restart = target.ShutdownIfRunning();
            try
            {
                var batch = new FileBatch();
                var original = batch.Read(config);
                Require(original != null, "AddonFailed");
                batch.Put(destination, package);
                batch.Put(config, Enable(original));
                batch.Commit(() => Require(!SteamTarget.Running() && Installed(target.Root), "Close"), () => { }, () => { });
            }
            finally
            {
                if (restart) Require(target.StartClient(), "AddonRestartFailed");
            }
        }
    }
}
