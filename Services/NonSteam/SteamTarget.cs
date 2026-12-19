using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Playnite.SDK;

namespace LocalAchievements.Services.NonSteam
{
    internal static class Messages
    {
        internal static string T(string key) => ResourceProvider.GetString("LOCLocalAchievementsNS" + key);
        internal static void Require(bool condition, string key)
        {
            if (!condition) throw new InvalidOperationException(T(key));
        }
    }

    internal sealed class SteamTarget
    {
        private const string RegistryPath = @"HKEY_CURRENT_USER\Software\Valve\Steam";
        internal string Root;
        internal string Source;
        internal uint Active;
        internal uint Recent;
        internal List<uint> Accounts;
        internal string Config(uint id)
        {
            Messages.Require(id != 0 && Accounts.Contains(id), "AccountError");
            return Path.Combine(Root, "userdata", id.ToString(), "config");
        }

        internal static bool Running()
        {
            var processes = Process.GetProcessesByName("steam");
            foreach (var process in processes) process.Dispose();
            return processes.Length > 0;
        }

        internal bool ShutdownIfRunning()
        {
            if (!Running()) return false;
            var info = new ProcessStartInfo(Path.Combine(Root, "steam.exe"), "-shutdown")
            {
                WorkingDirectory = Root,
                UseShellExecute = false,
                CreateNoWindow = true
            };
            try
            {
                using (var request = Process.Start(info))
                    Messages.Require(request != null, "Close");
            }
            catch (System.ComponentModel.Win32Exception)
            {
                throw new InvalidOperationException(Messages.T("Close"));
            }

            var timer = Stopwatch.StartNew();
            while (timer.Elapsed < TimeSpan.FromSeconds(45))
            {
                System.Threading.Thread.Sleep(250);
                if (Running()) continue;
                System.Threading.Thread.Sleep(500);
                if (!Running()) return true;
            }
            throw new InvalidOperationException(Messages.T("Close"));
        }

        internal bool StartClient()
        {
            if (Running()) return true;
            var info = new ProcessStartInfo(Path.Combine(Root, "steam.exe"))
            {
                WorkingDirectory = Root,
                UseShellExecute = false
            };
            using (var process = Process.Start(info))
                return process != null;
        }

        internal static bool Protocol(string root)
        {
            string command = Registry.GetValue(@"HKEY_CLASSES_ROOT\steam\shell\open\command", "", "") as string;
            return command != null && command.TrimStart().TrimStart('"').StartsWith(
                Path.Combine(root, "steam.exe") + "\"", StringComparison.OrdinalIgnoreCase) && command.Contains("%1");
        }

        internal static SteamTarget Detect()
        {
            string exe = Registry.GetValue(RegistryPath, "SteamExe", null) as string;
            var paths = new Dictionary<string, string>
            {
                ["SteamExe"] = string.IsNullOrEmpty(exe) ? null : Path.GetDirectoryName(exe),
                ["SteamPath"] = Registry.GetValue(RegistryPath, "SteamPath", null) as string,
                ["InstallPath"] = Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\WOW6432Node\Valve\Steam", "InstallPath", null) as string
            };
            foreach (var pair in paths)
            {
                if (string.IsNullOrWhiteSpace(pair.Value) || !File.Exists(Path.Combine(pair.Value, "steam.exe"))) continue;
                var active = Registry.GetValue(RegistryPath + @"\ActiveProcess", "ActiveUser", null);
                var target = Scan(Path.GetFullPath(pair.Value), active is int id ? unchecked((uint)id) : 0);
                target.Source = pair.Key;
                return target;
            }
            throw new InvalidOperationException(Messages.T("NoSteam"));
        }

        internal static SteamTarget Scan(string root, uint active)
        {
            var target = new SteamTarget { Root = root, Active = active, Accounts = new List<uint>() };
            string userdata = Path.Combine(root, "userdata");
            if (Directory.Exists(userdata))
            {
                foreach (string folder in Directory.GetDirectories(userdata))
                {
                    string name = Path.GetFileName(folder);
                    if (uint.TryParse(name, out uint id) && id > 0 && id.ToString() == name &&
                        Directory.Exists(Path.Combine(folder, "config"))) target.Accounts.Add(id);
                }
            }
            string login = Path.Combine(root, "config", "loginusers.vdf");
            if (File.Exists(login))
            {
                var users = VdfText.Find(VdfText.Parse(File.ReadAllText(login)), "users");
                if (users != null)
                    foreach (uint id in target.Accounts)
                    {
                        var user = VdfText.Child(users, (76561197960265728UL + id).ToString());
                        if (VdfText.Value(user, "MostRecent") as string == "1") target.Recent = id;
                    }
            }
            return target;
        }

        internal bool Valid(SteamTarget current, uint id)
        {
            return id != 0 && Accounts.Contains(id) && current.Accounts.Contains(id) &&
                string.Equals(Root, current.Root, StringComparison.OrdinalIgnoreCase) &&
                (Active == 0 || Active == id) && (current.Active == 0 || current.Active == id) &&
                Recent == current.Recent;
        }
    }
}
