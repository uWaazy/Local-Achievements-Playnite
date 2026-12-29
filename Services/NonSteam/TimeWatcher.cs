using Newtonsoft.Json;
using Playnite.SDK;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;

namespace LocalAchievements.Services.NonSteam
{
    internal sealed class TimeWatcher : IDisposable
    {
        private readonly IPlayniteAPI api;
        private readonly SessionService sessions;
        private readonly Timer timer;
        private readonly List<FileSystemWatcher> watchers = new List<FileSystemWatcher>();
        private readonly object gate = new object();
        private bool disposed;
        private bool scanning;

        internal TimeWatcher(IPlayniteAPI api, SessionService sessions)
        {
            this.api = api;
            this.sessions = sessions;
            timer = new Timer(_ => Scan(), null, Timeout.Infinite, Timeout.Infinite);
        }

        internal void Queue()
        {
            lock (gate)
                if (!disposed) timer.Change(9000, Timeout.Infinite);
        }

        private void Scan()
        {
            lock (gate)
            {
                if (disposed) return;
                if (scanning) { Queue(); return; }
                scanning = true;
            }
            try
            {
                if (!Directory.Exists(sessions.Folder)) return;
                var links = new List<Link>();
                foreach (string path in Directory.GetFiles(sessions.Folder, "*.json"))
                {
                    if (!Guid.TryParse(Path.GetFileNameWithoutExtension(path), out Guid id)) continue;
                    try
                    {
                        var link = sessions.Read(id);
                        if (link?.ImportHigher == true && link.Game == id) links.Add(link);
                    }
                    catch (Exception ex) { AdvancedLogger.Log("[NonSteam] Link read: " + AdvancedLogger.FormatException(ex)); }
                }

                lock (gate)
                {
                    foreach (var watcher in watchers) watcher.Dispose();
                    watchers.Clear();
                }
                if (links.Count == 0) return;
                var target = SteamTarget.Detect();
                foreach (var group in links.Where(l => l.Root == target.Root && target.Accounts.Contains(l.Account)).GroupBy(l => l.Account))
                {
                    string config = target.Config(group.Key);
                    lock (gate)
                    {
                        if (disposed) return;
                        var watcher = new FileSystemWatcher(config, "localconfig.vdf");
                        watcher.Changed += (s, e) => Queue();
                        watcher.Created += (s, e) => Queue();
                        watcher.Renamed += (s, e) => Queue();
                        watchers.Add(watcher);
                        watcher.EnableRaisingEvents = true;
                    }
                    if (target.Active != 0 && target.Active != group.Key) continue;
                    try { Import(config, group); }
                    catch (Exception ex) { AdvancedLogger.Log("[NonSteam] Time import: " + AdvancedLogger.FormatException(ex)); }
                }
            }
            catch (Exception ex) { AdvancedLogger.Log("[NonSteam] Time watcher scan: " + AdvancedLogger.FormatException(ex)); }
            finally { lock (gate) scanning = false; }
        }

        private void Import(string config, IEnumerable<Link> links)
        {
            var shortcuts = ShortcutFile.Parse(File.ReadAllBytes(Path.Combine(config, "shortcuts.vdf")));
            var text = File.ReadAllText(Path.Combine(config, "localconfig.vdf")).TrimStart('\ufeff');
            if (!VdfText.ValidDocument(text)) return;
            var apps = VdfText.Find(VdfText.Parse(text), "UserLocalConfigStore", "Software", "Valve", "Steam", "apps");
            foreach (var link in links)
            {
                var node = shortcuts.Entries.FirstOrDefault(n => n.Id == link.Id);
                if (node == null || link.Id < 0x80000000 || !string.Equals(node.Text("Exe").Trim('"'), link.ShortcutExe, StringComparison.OrdinalIgnoreCase) ||
                    node.Text("LaunchOptions") != link.ShortcutArgs) continue;
                var app = VdfText.Child(apps, ShortcutFile.TimeKey(link.Id));
                if (!int.TryParse(VdfText.Value(app, "Playtime") as string, out int minutes) || minutes <= 0) continue;
                ulong total = (ulong)minutes * 60;
                uint last = node.Number("LastPlayTime");
                Playnite.SDK.Models.Game updated = null;
                api.MainView.UIDispatcher.Invoke(() =>
                {
                    lock (gate) if (disposed) return;
                    var game = api.Database.Games.Get(link.Game);
                    if (game == null || game.IsRunning || game.IsLaunching || game.Playtime >= total ||
                        game.PluginId == Guid.Parse("cb91dfc9-b977-43bf-8e70-55f46e410fab")) return;
                    if (JsonConvert.SerializeObject(sessions.Read(link.Game)) != JsonConvert.SerializeObject(link)) return;
                    var old = game.Playtime;
                    var activity = game.LastActivity;
                    try
                    {
                        game.Playtime = total;
                        var date = DateTimeOffset.FromUnixTimeSeconds(last).LocalDateTime;
                        if (last > 0 && date <= DateTime.Now && (!activity.HasValue || date > activity)) game.LastActivity = date;
                        api.Database.Games.Update(game);
                        updated = game;
                        AdvancedLogger.Log("[NonSteam] Steam → Playnite " + game.Id + " " + minutes);
                    }
                    catch
                    {
                        game.Playtime = old;
                        game.LastActivity = activity;
                        throw;
                    }
                });
                if (updated != null && link.Snapshot)
                {
                    try { sessions.RefreshSnapshot(updated, null, link); }
                    catch (Exception ex) { AdvancedLogger.Log("[NonSteam] Snapshot after time import: " + AdvancedLogger.FormatException(ex)); }
                }
            }
        }

        public void Dispose()
        {
            lock (gate)
            {
                disposed = true;
                timer.Dispose();
                foreach (var watcher in watchers) watcher.Dispose();
                watchers.Clear();
            }
        }
    }
}
