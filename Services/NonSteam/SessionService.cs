using Newtonsoft.Json;
using Playnite.SDK.Models;
using System;
using System.IO;
using System.Linq;
using static LocalAchievements.Services.NonSteam.Messages;

namespace LocalAchievements.Services.NonSteam
{
    internal sealed class SessionService
    {
        internal readonly string Folder;
        internal SessionService(string data) { Folder = Path.Combine(data, "NonSteam"); }

        internal Link Read(Guid game)
        {
            string path = Path.Combine(Folder, game + ".json");
            return File.Exists(path) ? JsonConvert.DeserializeObject<Link>(File.ReadAllText(path)) : null;
        }

        internal void Check(Game game, GameAction action)
        {
            if (action?.Type != GameActionType.URL) return;
            Link link = Read(game.Id);
            if (link?.Managed == null || (action.Name != link.Managed.Name && action.Path != link.Managed.Path)) return;
            var target = SteamTarget.Detect();
            Require(link.Game == game.Id && link.Root == target.Root &&
                (target.Active == link.Account || (!SteamTarget.Running() && target.Recent == link.Account)), "AccountError");
            Require(SteamTarget.Protocol(target.Root) && Launch.Valid(action, link.Id), "Protocol");
            var path = Path.Combine(target.Config(link.Account), "shortcuts.vdf");
            var node = ShortcutFile.Parse(File.ReadAllBytes(path)).Entries.SingleOrDefault(n => n.Id == link.Id);
            Require(node != null && node.Text("Exe").Trim('"') == link.Exe && File.Exists(link.Exe) &&
                node.Text("StartDir").Trim('"') == link.Directory && Directory.Exists(link.Directory) &&
                node.Text("LaunchOptions") == link.Args, "Changed");
        }

        internal void Stopped(Game game, ulong elapsed, string progressPath)
        {
            Link link = Read(game.Id);
            if (link == null || (!link.Record && !link.Snapshot)) return;
            var batch = new FileBatch();
            if (link.Record)
            {
                var end = DateTime.UtcNow;
                string log = Path.Combine(Folder, "sessions", game.Id.ToString(), end.Ticks + ".json");
                batch.Put(log, ProgressStore.Json(new { link.Game, link.Id, EndUtc = end, ElapsedSeconds = elapsed, game.Playtime }));
            }
            if (link.Snapshot)
            {
                var achievements = ProgressStore.ReadAchievements(progressPath);
                batch.Put(Path.Combine(Folder, game.Id + ".progress.json"), ProgressStore.Snapshot(game, link, achievements));
            }
            batch.Commit(() => Require(Read(game.Id)?.Id == link.Id, "Changed"), () => { }, () => { });
        }

        internal int RefreshAllSnapshots(Playnite.SDK.IPlayniteAPI api, Func<Guid, string> getProgressPath)
        {
            if (api == null || !Directory.Exists(Folder)) return 0;
            int updated = 0;
            foreach (var file in Directory.GetFiles(Folder, "*.json"))
            {
                string stem = Path.GetFileNameWithoutExtension(file);
                if (!Guid.TryParse(stem, out Guid gameId)) continue;
                try
                {
                    Link link = Read(gameId);
                    if (link == null || !link.Snapshot || link.Game != gameId) continue;
                    var game = api.Database.Games.Get(gameId);
                    if (game == null) continue;
                    var achievements = ProgressStore.ReadAchievements(getProgressPath(gameId));
                    var batch = new FileBatch();
                    batch.Put(Path.Combine(Folder, gameId + ".progress.json"), ProgressStore.Snapshot(game, link, achievements));
                    batch.Commit(() => Require(Read(gameId)?.Id == link.Id, "Changed"), () => { }, () => { });
                    updated++;
                }
                catch (Exception ex)
                {
                    AdvancedLogger.Log("[NonSteam] Snapshot refresh skipped for " + gameId + ": " + ex.GetType().Name);
                }
            }
            if (updated > 0)
                AdvancedLogger.Log($"[NonSteam] Refreshed {updated} linked shortcut snapshot(s).");
            return updated;
        }
    }
}
