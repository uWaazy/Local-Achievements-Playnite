using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Playnite.SDK.Models;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using static LocalAchievements.Services.NonSteam.Messages;

namespace LocalAchievements.Services.NonSteam
{
    internal sealed partial class Integration
    {
        private sealed class RemovalBackup
        {
            public Link Link;
            public byte[] Shortcut;
            public byte[] Snapshot;
            public Dictionary<string, byte[]> Art = new Dictionary<string, byte[]>();
            public Dictionary<long, byte[]> Sessions = new Dictionary<long, byte[]>();
            public bool RemovedTime;
            public string ActionsAfter;
            public bool LibraryAfter;
        }

        private static string BackupPath(string folder, uint account, Guid game) =>
            Path.Combine(folder, "backups", "removals", account.ToString(), game + ".json");
        internal string RemovalPath => BackupPath(folder, Account, Game.Id);

        internal static Operation? QuickAction(string folder, SteamTarget target, uint account, Guid game)
        {
            if (!target.Valid(target, account)) return null;
            var path = Path.Combine(folder, game + ".json");
            if (!File.Exists(path))
                return File.Exists(BackupPath(folder, account, game)) ? Operation.UndoRemove : (Operation?)null;
            var link = JsonConvert.DeserializeObject<Link>(File.ReadAllText(path));
            if (link == null || link.Game != game || link.Account != account ||
                !string.Equals(link.Root, target.Root, StringComparison.OrdinalIgnoreCase)) return null;
            var vdf = Path.Combine(target.Config(account), "shortcuts.vdf");
            if (!File.Exists(vdf)) return null;
            return ShortcutFile.Parse(File.ReadAllBytes(vdf)).Entries.Any(n => MatchesLink(n, link))
                ? Operation.Remove : (Operation?)null;
        }
        private string SnapshotPath => Path.Combine(folder, Game.Id + ".progress.json");
        private string SessionsPath => Path.Combine(folder, "sessions", Game.Id.ToString());
        internal bool ChangesBackupTime => changeBackupTime;
        internal IEnumerable<string> ReviewPaths()
        {
            int sessions = 0;
            foreach (var path in Batch.Paths)
            {
                if (Path.GetDirectoryName(path) == SessionsPath) sessions++;
                else yield return path;
            }
            if (sessions > 0) yield return T("SessionFiles") + " · " + sessions + " · " + SessionsPath;
        }

        private bool changeBackupTime;
        private ulong? backupMinutes;
        private Link restoredLink;

        private static bool MatchesLink(ShortcutFile.Node node, Link link) =>
            node.Id == link.Id && string.Equals(node.Text("Exe").Trim('"'), link.ShortcutExe, StringComparison.OrdinalIgnoreCase) &&
            string.Equals(node.Text("StartDir").Trim('"'), link.Directory, StringComparison.OrdinalIgnoreCase) &&
            node.Text("LaunchOptions") == link.ShortcutArgs;

        private bool Owned(byte[] data)
        {
            if (data == null) return false;
            var item = JObject.Parse(ShortcutFile.Utf8.GetString(data));
            return Guid.TryParse((string)item["Game"], out var gameId) && gameId == Game.Id && item.Value<uint?>("Id") == Id;
        }

        private void ChangeTime(ulong? minutes)
        {
            changeBackupTime = true;
            backupMinutes = minutes;
            Batch.Put(Local, ProgressStore.SetMinutes(Batch.Read(Local), Id, minutes));
        }

        private void BackupRemoval(ShortcutFile.Node old)
        {
            Require(MatchesLink(old, Previous), "Changed");
            var backup = new RemovalBackup
            {
                Link = Previous,
                Shortcut = ShortcutFile.EncodeEntry(old),
                ActionsAfter = replacement == null ? OriginalActions : JsonConvert.SerializeObject(replacement),
                LibraryAfter = replacementLibraryAction ?? originalLibraryAction
            };
            foreach (var suffix in Artwork.Suffixes)
            {
                if (!Previous.ArtHashes.TryGetValue(suffix, out var hash)) continue;
                string path = Path.Combine(Grid, Id + suffix + ".png");
                var bytes = Batch.Read(path);
                if (bytes == null || Artwork.Digest(bytes) != hash) continue;
                backup.Art.Add(suffix, bytes);
                Batch.Put(path, null);
            }
            var snapshot = Batch.Read(SnapshotPath);
            if (Owned(snapshot))
            {
                backup.Snapshot = snapshot;
                Batch.Put(SnapshotPath, null);
            }
            if (Directory.Exists(SessionsPath))
            {
                foreach (string path in Directory.GetFiles(SessionsPath, "*.json"))
                {
                    string stem = Path.GetFileNameWithoutExtension(path);
                    if (!long.TryParse(stem, out var ticks) || ticks <= 0 || ticks.ToString() != stem) continue;
                    var bytes = Batch.Read(path);
                    if (!Owned(bytes)) continue;
                    backup.Sessions.Add(ticks, bytes);
                    Batch.Put(path, null);
                }
            }
            if (Previous.ExportedMinutes.HasValue && SteamMinutes(Id) == Previous.ExportedMinutes &&
                Previous.OriginalMinutes != Previous.ExportedMinutes)
            {
                ChangeTime(Previous.OriginalMinutes);
                backup.RemovedTime = true;
            }
            Batch.BackupFirst = RemovalPath;
            Batch.Put(RemovalPath, ProgressStore.Json(backup));
        }

        private void RestoreBackup()
        {
            Require(Previous == null, "Duplicate");
            var bytes = Batch.Read(RemovalPath);
            Require(bytes != null, "NoBackup");
            var backup = JsonConvert.DeserializeObject<RemovalBackup>(ShortcutFile.Utf8.GetString(bytes));
            var link = backup?.Link;
            Require(link != null && link.Game == Game.Id && link.Account == Account &&
                string.Equals(link.Root, Target.Root, StringComparison.OrdinalIgnoreCase), "AccountError");
            Id = link.Id;
            ShortcutFile.GameId(Id);
            EnsureUniqueLink();
            var node = ShortcutFile.Parse(backup.Shortcut).Entries.SingleOrDefault();
            Require(node != null && MatchesLink(node, link) && File.Exists(link.Exe) && File.Exists(link.ShortcutExe) && Directory.Exists(link.Directory), "Changed");
            Require(!FileData.Entries.Any(n => n.Id == Id ||
                (string.Equals(n.Text("Exe").Trim('"'), link.ShortcutExe, StringComparison.OrdinalIgnoreCase) &&
                n.Text("LaunchOptions") == link.ShortcutArgs &&
                string.Equals(n.Text("AppName"), node.Text("AppName"), StringComparison.OrdinalIgnoreCase))), "Duplicate");
            if (link.Managed != null)
            {
                Require(backup.ActionsAfter == OriginalActions && backup.LibraryAfter == originalLibraryAction &&
                    Launch.Valid(link.Managed, Id) && SteamTarget.Protocol(Target.Root), "Changed");
                replacement = Copies();
                if (link.RouteExtraActions)
                {
                    SuspendPrimaryPlayAction(replacement, link.Original);
                    replacementLibraryAction = false;
                }
                else if (link.SuspendedActions != null)
                {
                    SuspendPlayActions(replacement);
                    replacementLibraryAction = false;
                }
                else if (link.LibraryActionEnabled.HasValue) replacementLibraryAction = false;
                else
                {
                    var source = replacement.SingleOrDefault(a => SameSource(a, link.Original));
                    Require(source != null, "Changed");
                    source.IsPlayAction = false;
                }
                if (link.Repaired != null)
                    replacement.RemoveAll(a => SameSource(a, link.Repaired));
                replacement.Insert(0, link.Managed.GetCopy());
            }
            foreach (var suffix in Artwork.Suffixes)
            {
                if (!backup.Art.TryGetValue(suffix, out var art)) continue;
                Require(link.ArtHashes.TryGetValue(suffix, out var hash) && Artwork.Digest(art) == hash &&
                    Artwork.Existing(Grid, Id, suffix) == null, "Changed");
                RestoreFile(Path.Combine(Grid, Id + suffix + ".png"), art);
            }
            if (backup.Snapshot != null)
            {
                Require(Owned(backup.Snapshot), "Changed");
                RestoreFile(SnapshotPath, backup.Snapshot);
            }
            foreach (var session in backup.Sessions)
            {
                Require(session.Key > 0 && Owned(session.Value), "Changed");
                RestoreFile(Path.Combine(SessionsPath, session.Key + ".json"), session.Value);
            }
            if (backup.RemovedTime)
            {
                Require(SteamMinutes(Id) == link.OriginalMinutes && link.ExportedMinutes.HasValue, "Changed");
                ChangeTime(link.ExportedMinutes);
            }
            FileData.Entries.Add(node);
            Batch.Put(Vdf, FileData.Encode());
            Batch.Put(LinkPath, ProgressStore.Json(link));
            restoredLink = link;
        }

        private void RestoreFile(string path, byte[] bytes)
        {
            Require(Batch.Read(path) == null, "Changed");
            Batch.Put(path, bytes);
        }
    }
}
