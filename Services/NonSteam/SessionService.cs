using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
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

        internal void RepairLaunches(Playnite.SDK.IPlayniteAPI api, Func<Game, bool> eligible, System.Threading.CancellationToken token)
        {
            if (!Directory.Exists(Folder)) return;
            SteamTarget target = null;
            foreach (var file in Directory.EnumerateFiles(Folder, "*.json"))
            {
                if (token.IsCancellationRequested) return;
                if (!Guid.TryParse(Path.GetFileNameWithoutExtension(file), out var id)) continue;
                try
                {
                    var link = Read(id);
                    if (link?.Managed == null || link.PlayViaSteam == false || link.Game != id) continue;
                    var game = api.Database.Games.Get(id);
                    if (game == null || game.IsRunning || game.IsLaunching || !eligible(game)) continue;
                    target = target ?? SteamTarget.Detect();
                    if ((target.Active != 0 ? target.Active : target.Recent) != link.Account ||
                        !SteamTarget.Protocol(target.Root)) continue;
                    var plan = new Integration(api, game, Folder, target, link.Account, null, launchOnly: true);
                    plan.Prepare();
                    if (!plan.Batch.Paths.Any() || token.IsCancellationRequested) continue;
                    plan.Apply();
                }
                catch (Exception ex)
                {
                    AdvancedLogger.Log("[NonSteam] Launch repair skipped: " + AdvancedLogger.FormatException(ex));
                }
            }
        }

        internal void Check(Game game, GameAction action)
        {
            if (action?.Type != GameActionType.URL) return;
            Link link = Read(game.Id);
            if (link?.Managed == null || (action.Name != link.Managed.Name && action.Path != link.Managed.Path)) return;
            ValidateSteamLink(game, action, link);
        }

        internal bool TryPrepareExtraActionRoute(Playnite.SDK.IPlayniteAPI api, Game game, GameAction action, out Link link, out Launch resolved)
        {
            link = null;
            resolved = null;
            if (game == null || action == null) return false;

            link = Read(game.Id);
            if (link == null || !link.RouteExtraActions || link.Managed == null || link.PlayViaSteam == false)
                return false;

            GameAction effectiveAction = action;
            if (action.Type == GameActionType.URL)
            {
                string rawPath = (action.Path ?? "").Trim().Trim('"');
                if (rawPath.StartsWith("steam://", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(action.Path, link.Managed.Path, StringComparison.OrdinalIgnoreCase))
                {
                    return false;
                }

                string expanded = rawPath;
                try { expanded = (api.ExpandGameVariables(game, rawPath) ?? rawPath).Trim().Trim('"'); } catch { }
                if (!expanded.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                    return false;

                effectiveAction = action.GetCopy();
                effectiveAction.Type = GameActionType.File;
            }
            else if (action.Type != GameActionType.File)
            {
                return false;
            }

            ValidateSteamLink(game, link.Managed, link);
            resolved = Launch.Resolve(api, game, effectiveAction);
            LaunchBridge.WritePending(Folder, game.Id, resolved);
            return true;
        }

        private static void ValidateSteamLink(Game game, GameAction managedAction, Link link)
        {
            var target = SteamTarget.Detect();
            Require(link.Game == game.Id && string.Equals(link.Root, target.Root, StringComparison.OrdinalIgnoreCase) &&
                (target.Active == link.Account || (!SteamTarget.Running() && target.Recent == link.Account)), "AccountError");
            Require(SteamTarget.Protocol(target.Root) && Launch.Valid(managedAction, link.Id), "Protocol");
            var path = Path.Combine(target.Config(link.Account), "shortcuts.vdf");
            var node = ShortcutFile.Parse(File.ReadAllBytes(path)).Entries.SingleOrDefault(n => n.Id == link.Id);
            Require(node != null &&
                string.Equals(node.Text("Exe").Trim('"'), link.ShortcutExe, StringComparison.OrdinalIgnoreCase) &&
                File.Exists(link.Exe) && File.Exists(link.ShortcutExe) &&
                string.Equals(node.Text("StartDir").Trim('"'), link.Directory, StringComparison.OrdinalIgnoreCase) &&
                Directory.Exists(link.Directory) &&
                node.Text("LaunchOptions") == link.ShortcutArgs, "Changed");
        }

        internal void Stopped(Game game, ulong elapsed, string progressPath)
        {
            Link link = Read(game.Id);
            if (link == null || (!link.Record && !link.Snapshot)) return;
            if (link.Record)
            {
                var batch = new FileBatch();
                var end = DateTime.UtcNow;
                string log = Path.Combine(Folder, "sessions", game.Id.ToString(), end.Ticks + ".json");
                batch.Put(log, ProgressStore.Json(new { link.Game, link.Id, EndUtc = end, ElapsedSeconds = elapsed, game.Playtime }));
                batch.Commit(() => Require(SameLink(Read(game.Id), link), "Changed"), () => { }, () => { });
            }
            if (link.Snapshot) RefreshSnapshot(game, progressPath, link);
        }

        private static bool SameLink(Link current, Link expected) =>
            current != null && JsonConvert.SerializeObject(current) == JsonConvert.SerializeObject(expected);

        internal bool RefreshSnapshot(Game game, string progressPath, Link expected = null)
        {
            var link = expected ?? Read(game.Id);
            if (link == null || !link.Snapshot || link.Game != game.Id) return false;
            JObject achievements = null;
            try { achievements = ProgressStore.ReadAchievements(progressPath); }
            catch (Exception ex)
            {
                AdvancedLogger.Log("[NonSteam] Achievement source unavailable: " + AdvancedLogger.FormatException(ex));
            }
            var batch = new FileBatch();
            ProgressStore.StageSnapshot(batch, Path.Combine(Folder, game.Id + ".progress.json"), game, link, achievements);
            bool changed = batch.Paths.Any();
            batch.Commit(() => Require(SameLink(Read(game.Id), link), "Changed"), () => { }, () => { });
            return changed;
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
                    if (RefreshSnapshot(game, getProgressPath(gameId), link)) updated++;
                }
                catch (Exception ex)
                {
                    AdvancedLogger.Log("[NonSteam] Snapshot refresh skipped for " + gameId + ": " + AdvancedLogger.FormatException(ex));
                }
            }
            if (updated > 0)
                AdvancedLogger.Log($"[NonSteam] Refreshed {updated} linked shortcut snapshot(s).");
            return updated;
        }
    }
}
