using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Playnite.SDK;
using Playnite.SDK.Models;
using Playnite.SDK.Plugins;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using static LocalAchievements.Services.NonSteam.Messages;

namespace LocalAchievements.Services.NonSteam
{
    internal enum ApplyResult { Saved, SteamStarted, SteamStartFailed }
    internal enum Operation { Save, Bind, Recover, Restore, Unlink, Remove, ClearArt, UndoRemove, RefreshInfo, RepairLaunch }

    internal sealed partial class Integration
    {
        internal readonly Game Game;
        internal readonly SteamTarget Target;
        internal readonly uint Account;
        internal readonly string Config;
        internal readonly string Grid;
        internal readonly string Lost;
        internal readonly Link Previous;
        internal readonly ShortcutFile FileData;
        internal readonly List<Launch> Actions = new List<Launch>();
        internal readonly List<Artwork> Images = new List<Artwork>();
        internal readonly List<Artwork> Sources = new List<Artwork>();
        internal readonly FileBatch Batch = new FileBatch();
        internal readonly JObject Achievements;
        internal readonly string LinkPath;
        internal readonly string Vdf;
        internal readonly string Local;
        internal readonly ulong Seconds;
        internal readonly string OriginalActions;
        private readonly bool originalLibraryAction;
        private readonly IPlayniteAPI api;
        private readonly string folder;
        private readonly string name;
        internal bool UseSteam;
        internal bool RouteExtraActions;
        internal string BridgeExeOverride { get; set; }
        internal bool Record;
        internal bool ImportHigher { get; set; }
        internal bool Snapshot;
        internal int TimeMode { get; set; }
        internal Launch Selected;
        internal ShortcutFile.Node Existing;
        internal bool CreatesShortcut { get; private set; }
        internal Operation Mode { get; set; }
        internal GameAction Repair { get; set; }
        internal uint Id;
        private List<GameAction> replacement;
        private bool? replacementLibraryAction;
        private ulong desiredSeconds;
        private DateTime? lastPlayed;
        private string stagedBridgeExe;
        private string stagedBridgeArgs;

        internal Integration(IPlayniteAPI api, Game game, string folder, SteamTarget target, uint account, string progressPath, bool launchOnly = false)
        {
            this.api = api;
            this.folder = folder;
            Game = game;
            name = game.Name;
            Seconds = desiredSeconds = game.Playtime;
            OriginalActions = JsonConvert.SerializeObject(game.GameActions);
            originalLibraryAction = game.IncludeLibraryPluginAction;
            Target = target;
            Account = account;
            Config = target.Config(account);
            Grid = Path.Combine(Config, "grid");
            Lost = Path.Combine(target.Root, "userdata", "0", "config");
            LinkPath = Path.Combine(folder, game.Id + ".json");
            Vdf = Path.Combine(Config, "shortcuts.vdf");
            Local = Path.Combine(Config, "localconfig.vdf");
            byte[] saved = Batch.Read(LinkPath);
            if (saved != null)
            {
                Previous = JsonConvert.DeserializeObject<Link>(ShortcutFile.Utf8.GetString(saved));
                Require(Previous != null && Previous.Game == game.Id && Previous.Account == account &&
                    string.Equals(Previous.Root, target.Root, StringComparison.OrdinalIgnoreCase), "AccountError");
                UseSteam = Previous.PlayViaSteam ?? true;
                RouteExtraActions = Previous.RouteExtraActions;
                Record = Previous.Record;
                ImportHigher = Previous.ImportHigher;
                Snapshot = Previous.Snapshot;
            }
            else
            {
                UseSteam = true;
                Record = true;
                ImportHigher = true;
                Snapshot = true;
                TimeMode = File.Exists(Local) ? 2 : 0;
            }
            FileData = ShortcutFile.Parse(Batch.Read(Vdf));
            if (launchOnly)
            {
                Mode = Operation.RepairLaunch;
                return;
            }
            foreach (var action in game.GameActions ?? new ObservableCollection<GameAction>())
            {
                if (action.Type != GameActionType.File && action.Type != GameActionType.URL) continue;
                if (action.Type == GameActionType.URL && !(action.Path ?? "").StartsWith("com.epicgames.launcher://", StringComparison.OrdinalIgnoreCase)) continue;
                try { Actions.Add(Launch.Resolve(api, game, action)); }
                catch (Exception ex) { AdvancedLogger.Log("[NonSteam] Action resolve skipped: " + AdvancedLogger.FormatException(ex)); }
            }
            if (game.PluginId != Guid.Empty && (originalLibraryAction || Previous?.LibraryActionEnabled.HasValue == true))
            {
                try
                {
                    var library = api.Addons.Plugins.FirstOrDefault(p => p.Id == game.PluginId) as LibraryPlugin;
                    if (library != null)
                    {
                        foreach (var controller in library.GetPlayActions(new GetPlayActionsArgs { Game = game }).OfType<AutomaticPlayController>())
                        {
                            try { Actions.Add(Launch.ResolveController(api, game, controller)); }
                            catch (Exception ex) { AdvancedLogger.Log("[NonSteam] Library action: " + AdvancedLogger.FormatException(ex)); }
                        }
                    }
                }
                catch (Exception ex) { AdvancedLogger.Log("[NonSteam] Library actions: " + AdvancedLogger.FormatException(ex)); }
            }
            if (Previous?.CustomSource == true && Previous.Original != null)
            {
                try
                {
                    var custom = Launch.Resolve(api, game, Previous.Original);
                    custom.CustomSelection = true;
                    Actions.Add(custom);
                }
                catch (Exception ex) { AdvancedLogger.Log("[NonSteam] Saved action: " + AdvancedLogger.FormatException(ex)); }
            }
            foreach (var discovered in Launch.DiscoverInstallExecutables(api, game, Actions))
                Actions.Add(discovered);
            Selected = Actions.FirstOrDefault(a => string.Equals(a.Exe, Previous?.Exe, StringComparison.OrdinalIgnoreCase) && a.Args == Previous?.Args);
            bool legacyAuto = Previous != null && !Previous.PlayViaSteam.HasValue && Previous.CustomSource &&
                Previous.Original?.Name == Path.GetFileName(Previous.Exe) + " (Auto)" &&
                string.IsNullOrEmpty(Previous.Args) && Launch.IsProtectedStorePath(Previous.Exe);
            if (Previous == null || legacyAuto)
            {
                var helper = Actions.FirstOrDefault(a => Launch.IsProtectedStorePath(a.Exe) &&
                    Path.GetFileName(a.Exe).Equals("gamelaunchhelper.exe", StringComparison.OrdinalIgnoreCase) &&
                    (!legacyAuto || string.Equals(a.Directory, Previous.Directory, StringComparison.OrdinalIgnoreCase)));
                Selected = helper ?? Selected;
            }
            Selected = Selected ?? Actions.FirstOrDefault(a => a.Original.IsPlayAction) ?? Actions.FirstOrDefault();
            Existing = FileData.Entries.SingleOrDefault(n => n.Id == Previous?.Id);
            if (Previous == null && Selected != null)
                Existing = FileData.Entries.FirstOrDefault(n => Selected.Matches(n) && n.Text("AppName") == name);
            try { Achievements = ProgressStore.ReadAchievements(progressPath); }
            catch (Exception ex) { AdvancedLogger.Log("[NonSteam] Achievements read: " + AdvancedLogger.FormatException(ex)); }
            for (int i = 0; i < Artwork.Suffixes.Length; i++)
            {
                string suffix = Artwork.Suffixes[i];
                try { Images.Add(Artwork.Load(Artwork.Source(api, game, i), suffix)); }
                catch (Exception) { Images.Add(new Artwork { Suffix = suffix }); }
            }
            Sources.AddRange(Images);
        }

        internal List<ShortcutFile.Node> LostEntries()
        {
            return ShortcutFile.Parse(Batch.Read(Path.Combine(Lost, "shortcuts.vdf"))).Entries;
        }

        internal ulong? SteamMinutes(uint id) => ProgressStore.Minutes(Batch.Read(Local), id);

        internal string Report()
        {
            uint id = Previous?.Id ?? Existing?.Id ?? 0;
            var node = FileData.Entries.FirstOrDefault(n => n.Id == id);
            var action = Game.GameActions?.FirstOrDefault(a => a.Path == Previous?.Managed?.Path && a.Type == GameActionType.URL);
            return string.Join("\n", new[]
            {
                Target.Source + " · userdata/••" + Account % 100 + "/config",
                "Playnite " + Game.Id, "shortcuts.vdf · " + FileData.Entries.Count,
                T("Entry") + " · " + (node == null ? "—" : id.ToString()),
                id < 0x80000000 ? "—" : ShortcutFile.Url(id),
                "steam:// · " + SteamTarget.Protocol(Target.Root),
                T("Action") + " · " + action?.Type + " · " + action?.IsPlayAction + " · " + action?.TrackingMode,
                Path.GetFileName(Selected?.Exe) + " · " + Path.GetFileName(Selected?.Directory) + " · " + (Selected?.Args.Length > 0 ? "***" : "—"),
                T("Art") + " · " + string.Join(", ", Images.Select(a => a.Suffix + "=" + (a.Bytes != null) + "/" + (Artwork.Existing(Grid, id, a.Suffix) != null))),
                T("Hours") + " · " + Seconds / 60 + " / " + (id == 0 ? "—" : SteamMinutes(id)?.ToString() ?? "—"),
                T("Snapshot") + " · " + (Achievements != null),
                "*.bak · " + Directory.GetFiles(Config, "*.la-*.bak").Length
            });
        }

        internal void ValidateLaunch()
        {
            Require(Previous?.Managed != null && !Game.IsRunning && !Game.IsLaunching &&
                Target.Valid(SteamTarget.Detect(), Account) && SteamTarget.Protocol(Target.Root), "Changed");
            var node = ShortcutFile.Parse(File.ReadAllBytes(Vdf)).Entries.SingleOrDefault(n => n.Id == Previous.Id);
            bool nodeMatches = node != null && Selected != null && MatchesLink(node, Previous) && File.Exists(Selected.Exe) &&
                File.Exists(Previous.ShortcutExe) &&
                node.Text("StartDir").Trim('"') == Selected.Directory;
            bool actionsOk = !Game.IncludeLibraryPluginAction &&
                (Previous.RouteExtraActions ? Game.GameActions.Count(a => a.IsPlayAction) >= 1 : Game.GameActions.Count(a => a.IsPlayAction) == 1) &&
                Game.GameActions.Any(a => Launch.Valid(a, Previous.Id));
            Require(nodeMatches && actionsOk, "ActionError");
        }

        private void EnsureUniqueLink()
        {
            if (!Directory.Exists(folder)) return;
            foreach (var path in Directory.GetFiles(folder, "*.json"))
            {
                if (!Guid.TryParse(Path.GetFileNameWithoutExtension(path), out Guid other) || other == Game.Id) continue;
                var link = JsonConvert.DeserializeObject<Link>(File.ReadAllText(path));
                Require(link != null && (link.Account != Account || link.Id != Id), "Duplicate");
            }
        }

        internal void Prepare()
        {
            Require(!Game.IsRunning && !Game.IsLaunching, "Changed");
            if ((int)Mode >= (int)Operation.Restore) TimeMode = 0;
            PrepareChanges();
            if (replacement != null || TimeMode == 1)
            {
                var backup = Path.Combine(folder, "backups", Game.Id + "." + Guid.NewGuid().ToString("N") + ".json");
                Batch.Put(backup, ProgressStore.Json(new { Game.Id, Game.Playtime, Game.LastActivity, Game.GameActions, Game.IncludeLibraryPluginAction }));
            }
        }

        private void PrepareChanges()
        {
            if (Mode == Operation.RepairLaunch)
            {
                Require(Previous?.Managed != null && UseSteam && Launch.Valid(Previous.Managed, Previous.Id), "Changed");
                Id = Previous.Id;
                var nodeToRepair = FileData.Entries.SingleOrDefault(n => n.Id == Id);
                Require(nodeToRepair != null && MatchesLink(nodeToRepair, Previous) && File.Exists(Previous.Exe) &&
                    Directory.Exists(Previous.Directory), "Changed");
                replacement = Copies();
                if (!RepairManagedActions(replacement, Previous, originalLibraryAction))
                {
                    replacement = null;
                    return;
                }
                replacementLibraryAction = false;
                Batch.Put(LinkPath, ProgressStore.Json(Previous));
                return;
            }
            if (Mode == Operation.RefreshInfo)
            {
                Require(Previous != null && Existing != null && MatchesLink(Existing, Previous), "Changed");
                Id = Previous.Id;
                Previous.Snapshot = true;
                StageSnapshot(Previous);
                Batch.Put(LinkPath, ProgressStore.Json(Previous));
                return;
            }
            if (Mode == Operation.UndoRemove)
            {
                RestoreBackup();
                return;
            }
            if (Mode == Operation.ClearArt)
            {
                Require(Previous != null, "Missing");
                Id = Previous.Id;
                var current = FileData.Entries.SingleOrDefault(n => n.Id == Id);
                Require(current != null && current.Text("Exe").Trim('"') == Previous.ShortcutExe, "Changed");
                foreach (var suffix in Artwork.Suffixes)
                {
                    if (!Previous.ArtHashes.TryGetValue(suffix, out string digest)) continue;
                    var path = Path.Combine(Grid, Id + suffix + ".png");
                    var bytes = Batch.Read(path);
                    if (bytes == null || Artwork.Digest(bytes) != digest) continue;
                    if (suffix == "_icon" && current.Text("icon") == path) current.Set("icon", "");
                    Batch.Put(path, null);
                    Previous.ArtHashes.Remove(suffix);
                }
                Require(Batch.Paths.Any(), "MissingArt");
                Batch.Put(Vdf, FileData.Encode());
                Batch.Put(LinkPath, ProgressStore.Json(Previous));
                return;
            }
            bool detach = Mode == Operation.Unlink || Mode == Operation.Remove || Mode == Operation.Restore;
            if (detach)
            {
                Require(Previous != null, "Missing");
                Id = Previous.Id;
                if (Previous.Managed != null) RestoreActions();
                if (Mode == Operation.Restore)
                {
                    Previous.Managed = null;
                    Previous.PlayViaSteam = false;
                    Previous.Repaired = null;
                    Previous.SuspendedActions = null;
                    Previous.LibraryActionEnabled = null;
                    Batch.Put(LinkPath, ProgressStore.Json(Previous));
                    return;
                }
                if (Mode == Operation.Remove)
                {
                    var old = FileData.Entries.SingleOrDefault(n => n.Id == Id);
                    Require(old != null, "Changed");
                    BackupRemoval(old);
                    FileData.Entries.Remove(old);
                    Batch.Put(Vdf, FileData.Encode());
                }
                Batch.Put(LinkPath, null);
                return;
            }

            Require(Selected != null, "ActionError");
            var node = Existing;
            if (Mode == Operation.Recover)
            {
                Require(node != null && Selected.Matches(node), "ActionError");
                var duplicate = FileData.Entries.FirstOrDefault(n => n.Id == node.Id || Selected.Matches(n));
                Require(duplicate == null, "Duplicate");
                FileData.Entries.Add(node);
                node.Set("icon", "");
            }
            else if (Mode == Operation.Bind)
            {
                Require(node != null && Selected.Matches(node) && FileData.Entries.Contains(node) &&
                    string.Equals(node.Text("StartDir").Trim('"'), Selected.Directory, StringComparison.OrdinalIgnoreCase), "ActionError");
            }
            else
            {
                Require(node == null || (Previous != null && node.Id == Previous.Id &&
                    node.Text("Exe").Trim('"') == Previous.ShortcutExe && node.Text("LaunchOptions") == Previous.ShortcutArgs), "BindFirst");
                if (node == null)
                {
                    uint id = Previous?.Id ?? ShortcutFile.GenerateId(Selected.Exe, name);
                    Require(!FileData.Entries.Any(n => n.Id == id), "Duplicate");
                    node = ShortcutFile.Node.Create(id);
                    CreatesShortcut = true;
                    FileData.Entries.Add(node);
                }
            }
            Id = node.Id;
            ShortcutFile.GameId(Id);
            EnsureUniqueLink();
            Require(Previous == null || Previous.Id == Id, "BindFirst");
            Require(!FileData.Entries.Any(n => n != node && Selected.Matches(n) &&
                string.Equals(n.Text("AppName"), name, StringComparison.OrdinalIgnoreCase)), "Duplicate");

            bool useBridge = UseSteam && RouteExtraActions && Mode != Operation.Bind;
            stagedBridgeExe = null;
            stagedBridgeArgs = null;
            if (useBridge)
            {
                string bridgeExe = !string.IsNullOrWhiteSpace(BridgeExeOverride) ? BridgeExeOverride : LaunchBridge.ExePath();
                Require(File.Exists(bridgeExe), "BridgeMissing");
                stagedBridgeExe = Path.GetFullPath(bridgeExe);
                stagedBridgeArgs = LaunchBridge.BuildArgs(Game.Id, folder);
                Selected.WriteBridge(node, name, stagedBridgeExe, stagedBridgeArgs);
            }
            else if (Mode != Operation.Bind)
            {
                Selected.Write(node, name);
            }

            var link = new Link
            {
                Game = Game.Id, Root = Target.Root, Account = Account, Id = Id, Exe = Selected.Exe,
                Directory = Selected.Directory, Args = Selected.Args, Original = Selected.Original.GetCopy(),
                Record = Record, Snapshot = Snapshot, CustomSource = Selected.CustomSelection, PlayViaSteam = UseSteam,
                RouteExtraActions = useBridge, BridgeExe = stagedBridgeExe, BridgeArgs = stagedBridgeArgs
            };
            link.ImportHigher = ImportHigher;
            if (Previous != null)
            {
                link.ArtHashes = Previous.ArtHashes;
                link.ExportedMinutes = Previous.ExportedMinutes;
                link.OriginalMinutes = Previous.OriginalMinutes;
            }
            foreach (var image in Images) image.Stage(Batch, link, Grid, node);
            Batch.Put(Vdf, FileData.Encode());
            if (TimeMode == 1)
            {
                ulong? minutes = SteamMinutes(Id);
                Require(minutes.HasValue && minutes.Value <= int.MaxValue, "TimeError");
                desiredSeconds = minutes.Value == Seconds / 60 ? Seconds : minutes.Value * 60;
                uint timestamp = node.Number("LastPlayTime");
                if (timestamp > 0 && timestamp <= DateTimeOffset.UtcNow.ToUnixTimeSeconds())
                    lastPlayed = DateTimeOffset.FromUnixTimeSeconds(timestamp).LocalDateTime;
            }
            if (TimeMode == 2)
            {
                var current = SteamMinutes(Id);
                if (current != link.ExportedMinutes) link.OriginalMinutes = current;
                link.ExportedMinutes = Seconds / 60;
                Batch.Put(Local, ProgressStore.Export(Batch.Read(Local), Id, Seconds));
            }
            if (Snapshot)
            {
                StageSnapshot(link);
            }
            if (Previous?.Managed != null) RestoreActions();
            if (UseSteam)
            {
                Require(SteamTarget.Protocol(Target.Root), "Protocol");
                if (replacement == null) replacement = Copies();
                link.LibraryActionEnabled = replacementLibraryAction ?? originalLibraryAction;
                replacementLibraryAction = false;
                if (!Selected.LibraryAction && !Selected.CustomSelection)
                {
                    var source = replacement.SingleOrDefault(a => SameSource(a, Selected.Original));
                    Require(source != null, "Changed");
                    link.Original = source.GetCopy();
                }
                var repair = Repair ?? Previous?.Repaired;
                if (repair == null)
                {
                    var staleUrls = replacement.Where(a => a.Type == GameActionType.URL && a.IsPlayAction &&
                        (a.Path ?? "").IndexOf("rungameid", StringComparison.OrdinalIgnoreCase) >= 0 &&
                        a.Path != ShortcutFile.Url(Id)).ToList();
                    if (staleUrls.Count == 1) repair = staleUrls[0];
                }
                if (repair != null)
                {
                    var oldUrl = replacement.SingleOrDefault(a => a.Type == GameActionType.URL && a.Path == repair.Path && a.Name == repair.Name);
                    Require(oldUrl != null, "Changed");
                    link.Repaired = oldUrl;
                    replacement.Remove(oldUrl);
                }
                Require(!replacement.Any(a => a.Path == ShortcutFile.Url(Id)), "Duplicate");
                link.SuspendedActions = useBridge
                    ? SuspendPrimaryPlayAction(replacement, link.Original)
                    : SuspendPlayActions(replacement);
                link.Managed = Selected.Build(Id, T("Play"));
                replacement.Insert(0, link.Managed);
            }
            Batch.Put(LinkPath, ProgressStore.Json(link));
        }

        private void StageSnapshot(Link link)
        {
            var activity = Game.LastActivity;
            if (lastPlayed.HasValue && (!activity.HasValue || lastPlayed > activity)) activity = lastPlayed;
            ProgressStore.StageSnapshot(Batch, SnapshotPath, Game, link, Achievements, desiredSeconds, activity);
        }

        private List<GameAction> Copies() => Game.GameActions?.Select(a => a.GetCopy()).ToList() ?? new List<GameAction>();
        private static bool SameSource(GameAction a, GameAction b) => a.Type == b.Type &&
            a.Path == b.Path && a.Name == b.Name && a.Arguments == b.Arguments && a.WorkingDir == b.WorkingDir;

        internal static bool RepairManagedActions(List<GameAction> actions, Link link, bool libraryEnabled)
        {
            var managed = actions.SingleOrDefault(a => a.Type == GameActionType.URL && a.Path == link.Managed.Path);
            if (link.RouteExtraActions)
            {
                if (managed != null && managed.IsPlayAction && !libraryEnabled)
                    return false;
            }
            else if (managed != null && managed.IsPlayAction && !libraryEnabled && actions.Count(a => a.IsPlayAction) == 1)
            {
                return false;
            }

            if (managed != null) actions.Remove(managed);
            if (link.SuspendedActions != null)
                RestorePlayActions(actions, link.SuspendedActions);
            else if (!link.LibraryActionEnabled.HasValue && link.Original?.IsPlayAction == true)
                RestorePlayActions(actions, new[] { link.Original });

            link.LibraryActionEnabled = link.LibraryActionEnabled ?? libraryEnabled;
            link.SuspendedActions = link.RouteExtraActions
                ? SuspendPrimaryPlayAction(actions, link.Original)
                : SuspendPlayActions(actions);
            var restored = managed ?? link.Managed.GetCopy();
            restored.IsPlayAction = true;
            actions.Insert(0, restored);
            return true;
        }

        internal static List<GameAction> SuspendPlayActions(List<GameAction> actions)
        {
            var suspended = actions.Where(a => a.IsPlayAction).Select(a => a.GetCopy()).ToList();
            foreach (var action in actions) action.IsPlayAction = false;
            return suspended;
        }

        internal static List<GameAction> SuspendPrimaryPlayAction(List<GameAction> actions, GameAction primary)
        {
            var suspended = new List<GameAction>();
            if (primary == null) return suspended;
            var match = actions.FirstOrDefault(a => a.IsPlayAction && SameSource(a, primary));
            if (match != null)
            {
                suspended.Add(match.GetCopy());
                match.IsPlayAction = false;
            }
            return suspended;
        }

        internal static void RestorePlayActions(List<GameAction> actions, IEnumerable<GameAction> suspended)
        {
            foreach (var saved in suspended)
            {
                var action = actions.FirstOrDefault(a => !a.IsPlayAction && SameSource(a, saved));
                if (action != null) action.IsPlayAction = true;
            }
        }

        private void RestoreActions()
        {
            replacement = Copies();
            var managed = replacement.SingleOrDefault(a => a.Type == GameActionType.URL && a.Path == Previous.Managed.Path);
            if (Mode == Operation.Remove) Require(managed != null && SameSource(managed, Previous.Managed), "Changed");
            if (managed == null)
                managed = replacement.SingleOrDefault(a => a.Type == GameActionType.URL && a.Name == Previous.Managed.Name &&
                    (a.Path ?? "").IndexOf("rungameid", StringComparison.OrdinalIgnoreCase) >= 0);
            if (managed != null) replacement.Remove(managed);
            if (Previous.Repaired != null && !replacement.Any(a => a.Path == Previous.Repaired.Path))
                replacement.Add(Previous.Repaired.GetCopy());
            if (Previous.SuspendedActions != null)
            {
                RestorePlayActions(replacement, Previous.SuspendedActions);
                replacementLibraryAction = Previous.LibraryActionEnabled;
                return;
            }
            if (Previous.LibraryActionEnabled.HasValue)
            {
                replacementLibraryAction = Previous.LibraryActionEnabled.Value;
                return;
            }
            var source = replacement.SingleOrDefault(a => SameSource(a, Previous.Original));
            if (source == null) replacement.Add(Previous.Original.GetCopy());
            else source.IsPlayAction = Previous.Original.IsPlayAction;
            if (!replacement.Any(a => a.IsPlayAction))
                replacement.First(a => SameSource(a, Previous.Original)).IsPlayAction = true;
        }

        internal bool WritesSteam => Batch.Paths.Any(p =>
            p.StartsWith(Config + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase));

        private void RefreshAfterShutdown()
        {
            // Steam can flush unrelated settings and shortcuts while exiting.
            Batch.Refresh(Local, (original, current) =>
            {
                if (TimeMode == 0 && !changeBackupTime) return current;
                Require(ProgressStore.Minutes(original, Id) == ProgressStore.Minutes(current, Id), "Changed");
                if (changeBackupTime) return ProgressStore.SetMinutes(current, Id, backupMinutes);
                return TimeMode == 2 ? ProgressStore.Export(current, Id, Seconds) : current;
            });
            if (!CreatesShortcut && Mode != Operation.Remove && Mode != Operation.UndoRemove) return;
            Batch.Refresh(Vdf, (original, current) =>
            {
                Require(current != null, "Changed");
                var fresh = ShortcutFile.Parse(current);
                if (Mode == Operation.Remove)
                {
                    var old = ShortcutFile.Parse(original).Entries.Single(n => n.Id == Id);
                    var found = fresh.Entries.SingleOrDefault(n => n.Id == Id);
                    Require(found != null && ShortcutFile.EncodeEntry(old).SequenceEqual(ShortcutFile.EncodeEntry(found)), "Changed");
                    fresh.Entries.Remove(found);
                }
                else
                {
                    var added = FileData.Entries.Single(n => n.Id == Id);
                    Require(!fresh.Entries.Any(n => n.Id == Id ||
                        (string.Equals(n.Text("Exe").Trim('"'), added.Text("Exe").Trim('"'), StringComparison.OrdinalIgnoreCase) &&
                         n.Text("LaunchOptions") == added.Text("LaunchOptions") &&
                         string.Equals(n.Text("AppName"), added.Text("AppName"), StringComparison.OrdinalIgnoreCase))), "Duplicate");
                    fresh.Entries.Add(added);
                }
                return fresh.Encode();
            });
        }

        internal ApplyResult Apply()
        {
            void ValidateAccount() => Require(Target.Valid(SteamTarget.Detect(), Account), "AccountError");
            return Apply(() =>
            {
                ValidateAccount();
                Require(!WritesSteam || !SteamTarget.Running(), "Close");
            }, Target.StartClient, () =>
            {
                ValidateAccount();
                return Target.ShutdownIfRunning();
            });
        }

        internal ApplyResult Apply(Action validateTarget, Func<bool> startSteam, Func<bool> shutdown = null)
        {
            Require(!Game.IsRunning && !Game.IsLaunching, "Changed");
            bool restart = WritesSteam && shutdown != null && shutdown();
            try
            {
                if (restart)
                {
                    validateTarget();
                    RefreshAfterShutdown();
                }
                Commit(validateTarget);
            }
            catch
            {
                if (restart) StartSteam(startSteam);
                throw;
            }
            return restart || CreatesShortcut ? StartSteam(startSteam) : ApplyResult.Saved;
        }

        private void Commit(Action validateTarget)
        {
            Batch.Commit(() =>
            {
                validateTarget();
                if (Mode != Operation.Restore && Mode != Operation.Unlink) EnsureUniqueLink();
                Require(!Game.IsRunning && !Game.IsLaunching && Game.Playtime == Seconds && Game.Name == name &&
                    JsonConvert.SerializeObject(Game.GameActions) == OriginalActions &&
                    Game.IncludeLibraryPluginAction == originalLibraryAction, "Changed");
            }, () =>
            {
                if (Mode == Operation.Restore || Mode == Operation.Unlink || Mode == Operation.ClearArt) return;
                var saved = ShortcutFile.Parse(File.ReadAllBytes(Vdf)).Entries.SingleOrDefault(n => n.Id == Id);
                if (Mode == Operation.Remove) { Require(saved == null, "Changed"); return; }
                if (Mode == Operation.RefreshInfo || Mode == Operation.RepairLaunch)
                {
                    Require(saved != null && MatchesLink(saved, Previous), "Changed");
                    return;
                }
                if (Mode == Operation.UndoRemove)
                {
                    Require(saved != null && MatchesLink(saved, restoredLink), "Changed");
                    return;
                }
                bool savedMatches = saved != null && File.Exists(Selected.Exe) &&
                    string.Equals(saved.Text("StartDir").Trim('"'), Selected.Directory, StringComparison.OrdinalIgnoreCase) &&
                    (stagedBridgeExe != null
                        ? string.Equals(saved.Text("Exe").Trim('"'), stagedBridgeExe, StringComparison.OrdinalIgnoreCase) && saved.Text("LaunchOptions") == stagedBridgeArgs
                        : Selected.Matches(saved));
                Require(savedMatches, "Changed");
                foreach (var art in Images.Where(a => a.Selected && a.Bytes != null))
                {
                    string path = Path.Combine(Grid, Id + art.Suffix + ".png");
                    Require(Artwork.Load(path, art.Suffix).Preview != null &&
                        (art.Suffix != "_icon" || saved.Text("icon") == path), "Changed");
                }
            }, UpdateGame);
            AdvancedLogger.Log("[NonSteam] " + Mode + " " + Game.Id + " / " + Id);
        }

        private static ApplyResult StartSteam(Func<bool> startSteam)
        {
            try
            {
                return startSteam() ? ApplyResult.SteamStarted : ApplyResult.SteamStartFailed;
            }
            catch (Exception ex)
            {
                AdvancedLogger.Log("[NonSteam] Steam start failed: " + AdvancedLogger.FormatException(ex));
                return ApplyResult.SteamStartFailed;
            }
        }

        private void UpdateGame()
        {
            if (replacement == null && TimeMode != 1) return;
            api.MainView.UIDispatcher.Invoke(() =>
            {
                var oldActions = Game.GameActions;
                var activity = Game.LastActivity;
                try
                {
                    if (replacement != null) Game.GameActions = new ObservableCollection<GameAction>(replacement);
                    if (replacementLibraryAction.HasValue) Game.IncludeLibraryPluginAction = replacementLibraryAction.Value;
                    Game.Playtime = desiredSeconds;
                    if (lastPlayed.HasValue && (!activity.HasValue || lastPlayed > activity)) Game.LastActivity = lastPlayed;
                    api.Database.Games.Update(Game);
                }
                catch
                {
                    Game.GameActions = oldActions;
                    Game.IncludeLibraryPluginAction = originalLibraryAction;
                    Game.LastActivity = activity;
                    Game.Playtime = Seconds;
                    throw;
                }
            });
        }
    }
}
