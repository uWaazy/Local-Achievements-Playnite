using Playnite.SDK;
using Playnite.SDK.Events;
using Playnite.SDK.Models;
using Playnite.SDK.Plugins;
using LocalAchievements.Services;
using LocalAchievements.Services.NonSteam;
using LocalAchievements.Views;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace LocalAchievements
{
    public class LocalAchievements : GenericPlugin
    {
        private static readonly ILogger logger = LogManager.GetLogger();
        private SuccessStorySyncService _syncService;
        private SteamPlaytimeService _playtimeService;
        private readonly SessionService nonSteam;
        private readonly TimeWatcher shortcutTimes;
        private CustomRunnerSyncService _customRunnerService;
        private readonly LocalAchievementsSettingsViewModel _settingsVM;
        private UpdateService _updateService;
        private FileSystemWatcher _successStoryWatcher;
        private System.Threading.Timer _reapplyTimer;
        private readonly HashSet<Guid> _pendingReapply = new HashSet<Guid>();
        private readonly HashSet<Guid> _reapplyRetried = new HashSet<Guid>();
        private readonly object _reapplyLock = new object();
        private class RestoredGameInfo
        {
            public Guid GameId { get; set; }
            public string Name { get; set; }
            public int Count { get; set; }
        }

        private readonly Dictionary<Guid, RestoredGameInfo> _pendingDisplay = new Dictionary<Guid, RestoredGameInfo>();
        private readonly object _pendingDisplayLock = new object();
        private readonly CancellationTokenSource _disposeCts = new CancellationTokenSource();
        private bool _restartPromptOpen;

        private readonly Guid SteamPluginId = Guid.Parse("cb91dfc9-b977-43bf-8e70-55f46e410fab");

        public override Guid Id { get; } = Guid.Parse("a1b2c3d4-e5f6-7890-1234-567890abcdef");

        public LocalAchievements(IPlayniteAPI api) : base(api)
        {
            Properties = new GenericPluginProperties { HasSettings = true };
            AdvancedLogger.Initialize(GetPluginUserDataPath());
            _settingsVM = new LocalAchievementsSettingsViewModel(this);
            _syncService = new SuccessStorySyncService(api);
            _playtimeService = new SteamPlaytimeService(api);
            nonSteam = new SessionService(GetPluginUserDataPath());
            shortcutTimes = new TimeWatcher(api, nonSteam);
            _customRunnerService = new CustomRunnerSyncService(api, GetPluginUserDataPath());
            _updateService = new UpdateService(Path.GetDirectoryName(typeof(LocalAchievements).Assembly.Location), () => _settingsVM.Settings.UpdateFeedUrl);
        }

        public override IEnumerable<GameMenuItem> GetGameMenuItems(GetGameMenuItemsArgs args)
        {
            string section = "Local Achievements";
            string playtimeSection = section + "|" + ResourceProvider.GetString("LOCLocalAchievementsPlaytimeMenuSection");
            string icon = Path.Combine(Path.GetDirectoryName(System.Reflection.Assembly.GetExecutingAssembly().Location), "icon.png");

            yield return new GameMenuItem
            {
                MenuSection = section,
                Description = ResourceProvider.GetString("LOCLocalAchievementsSyncAchievementsMenu"),
                Icon = icon,
                Action = (context) => SyncAchievementsFromMenu(context)
            };

            yield return new GameMenuItem
            {
                MenuSection = playtimeSection,
                Description = ResourceProvider.GetString("LOCLocalAchievementsSyncPlaytimeMenu"),
                Icon = icon,
                Action = (context) => SyncPlaytimeFromMenu(context)
            };

            if (_settingsVM.Settings.EnableSteamPlaytimeEditor)
            {
                yield return new GameMenuItem
                {
                    MenuSection = playtimeSection,
                    Description = "-"
                };

                yield return new GameMenuItem
                {
                    MenuSection = playtimeSection,
                    Description = ResourceProvider.GetString("LOCLocalAchievementsEditPlaytimeMenu"),
                    Icon = icon,
                    Action = (context) => EditPlaytimeFromMenu(context)
                };

                yield return new GameMenuItem
                {
                    MenuSection = playtimeSection,
                    Description = ResourceProvider.GetString("LOCLocalAchievementsPushPlaytimeMenu"),
                    Icon = icon,
                    Action = (context) => PushPlaytimeToSteamFromMenu(context)
                };
            }

            if (args?.Games?.Count == 1 && args.Games[0].PluginId != SteamPluginId &&
                !_syncService.IsSteamToolsGame(args.Games[0]))
            {
                yield return new GameMenuItem
                {
                    MenuSection = section,
                    Description = Messages.T("Title") + "...",
                    Icon = icon,
                    Action = context =>
                    {
                        var game = context.Games.Single();
                        new NonSteamWindow(PlayniteApi).Open(game, nonSteam.Folder,
                            _customRunnerService.GetSuccessStoryJsonPath(game.Id), _settingsVM.Settings.SelectMissingArtwork,
                            () => _settingsVM.Settings.SteamGridDbApiKey,
                            key => { _settingsVM.Settings.SteamGridDbApiKey = key; SavePluginSettings(_settingsVM.Settings); });
                        shortcutTimes.Queue();
                    }
                };
            }

            if (_settingsVM.Settings.EnableCustomRunnerTracking && args?.Games != null)
            {
                var exePaths = _settingsVM.Settings.GetActiveRunnerExePaths();
                if (args.Games.Any(g => _customRunnerService.MatchesConfiguredRunner(g, exePaths) || _customRunnerService.HasSavedState(g.Id)))
                {
                    string runnerSection = section + "|" + ResourceProvider.GetString("LOCLocalAchievementsRunnerMenuSection");

                    yield return new GameMenuItem
                    {
                        MenuSection = runnerSection,
                        Description = ResourceProvider.GetString("LOCLocalAchievementsRunnerViewMenu"),
                        Icon = icon,
                        Action = (context) => OpenCustomRunnerViewerFromMenu(context)
                    };

                    yield return new GameMenuItem
                    {
                        MenuSection = runnerSection,
                        Description = ResourceProvider.GetString("LOCLocalAchievementsRunnerSyncMenu"),
                        Icon = icon,
                        Action = (context) => SyncCustomRunnerFromMenu(context)
                    };
                }
            }

            yield return new GameMenuItem
            {
                MenuSection = section,
                Description = "-"
            };

            yield return new GameMenuItem
            {
                MenuSection = section,
                Description = ResourceProvider.GetString("LOCLocalAchievementsDiagnosticMenu"),
                Icon = icon,
                Action = (context) => CopyDiagnosticFromMenu(context)
            };
        }

        private void CopyDiagnosticFromMenu(GameMenuItemActionArgs context)
        {
            var game = context.Games.FirstOrDefault();
            if (game == null) return;

            string report = null;
            PlayniteApi.Dialogs.ActivateGlobalProgress((progress) =>
            {
                try
                {
                    var link = nonSteam.Read(game.Id);
                    report = link == null ? _syncService.Diagnose(game) :
                        new Integration(PlayniteApi, game, nonSteam.Folder, SteamTarget.Detect(), link.Account,
                            _customRunnerService.GetSuccessStoryJsonPath(game.Id)).Report();
                }
                catch (Exception ex)
                {
                    report = Messages.T("Invalid") + " (" + ex.GetType().Name + ")";
                }
            }, new GlobalProgressOptions(ResourceProvider.GetString("LOCLocalAchievementsDiagnosticProgress")));

            AdvancedLogger.Log(report);

            try { System.Windows.Clipboard.SetText(report ?? ""); } catch { }

            PlayniteApi.Dialogs.ShowMessage(
                string.Format(ResourceProvider.GetString("LOCLocalAchievementsDiagnosticDone"), report),
                ResourceProvider.GetString("LOCLocalAchievementsSteamToolsTitle"));
        }

        public override void Dispose()
        {
            shortcutTimes.Dispose();
            try
            {
                _disposeCts.Cancel();
                _disposeCts.Dispose();
            }
            catch { }

            try
            {
                PlayniteApi.Database.Games.ItemCollectionChanged -= Games_ItemCollectionChanged;

                if (_successStoryWatcher != null)
                {
                    _successStoryWatcher.EnableRaisingEvents = false;
                    _successStoryWatcher.Dispose();
                    _successStoryWatcher = null;
                }

                _reapplyTimer?.Dispose();
                _reapplyTimer = null;
            }
            catch (Exception ex)
            {
                logger.Error(ex, "Error while releasing plugin resources.");
            }
        }

        private void StartSuccessStoryWatcher()
        {
            try
            {
                string directory = _syncService.SuccessStoryDirectory;
                if (!Directory.Exists(directory))
                {
                    AdvancedLogger.Log("[REAPPLY] SuccessStory data folder not found; automatic restore is disabled.");
                    return;
                }

                _reapplyTimer = new System.Threading.Timer(_ => ProcessPendingReapply(), null, System.Threading.Timeout.Infinite, System.Threading.Timeout.Infinite);

                _successStoryWatcher = new FileSystemWatcher(directory, "*.json")
                {
                    NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName | NotifyFilters.Size,
                    IncludeSubdirectories = false
                };
                _successStoryWatcher.Changed += (sender, e) => QueueReapply(e.FullPath);
                _successStoryWatcher.Created += (sender, e) => QueueReapply(e.FullPath);
                _successStoryWatcher.Renamed += (sender, e) => QueueReapply(e.FullPath);
                _successStoryWatcher.EnableRaisingEvents = true;
            }
            catch (Exception ex)
            {
                AdvancedLogger.Log("[FAIL] Could not watch the SuccessStory folder: " + ex.Message);
            }
        }

        private void QueueReapply(string path)
        {
            try
            {
                if (!_settingsVM.Settings.AutoReapplyAchievements) return;
                if (!Guid.TryParse(Path.GetFileNameWithoutExtension(path), out Guid gameId)) return;
                if (SuccessStorySyncService.IsOwnWrite(path)) return;

                double? sinceOwnWrite = SuccessStorySyncService.SecondsSinceOwnWrite(path);
                if (sinceOwnWrite.HasValue && sinceOwnWrite.Value < 60)
                {
                    string gameName = PlayniteApi.Database.Games.Get(gameId)?.Name ?? gameId.ToString();
                    AdvancedLogger.Log($"[REAPPLY] SuccessStory rewrote the data of {gameName} {sinceOwnWrite.Value:0} s after our own write.");
                }

                lock (_reapplyLock) { _pendingReapply.Add(gameId); }
                _reapplyTimer?.Change(10000, System.Threading.Timeout.Infinite);
            }
            catch (Exception ex)
            {
                AdvancedLogger.Log("[FAIL] Could not queue a SuccessStory change: " + ex.Message);
            }
        }

        private bool MarkReapplyRetry(Guid id)
        {
            lock (_reapplyLock) { return _reapplyRetried.Add(id); }
        }

        private void ProcessPendingReapply()
        {
            List<Guid> ids;
            lock (_reapplyLock)
            {
                ids = _pendingReapply.ToList();
                _pendingReapply.Clear();
            }

            if (ids.Count == 0 || !_settingsVM.Settings.AutoReapplyAchievements) return;

            var restoredItems = new List<RestoredGameInfo>();
            bool retryScheduled = false;

            foreach (var id in ids)
            {
                try
                {
                    var game = PlayniteApi.Database.Games.Get(id);
                    if (game == null) continue;

                    if (_syncService.IsSteamToolsGame(game))
                    {
                        int count = _syncService.Sync(game, out string note);

                        if (count > 0)
                        {
                            var info = new RestoredGameInfo { GameId = game.Id, Name = game.Name, Count = count };
                            restoredItems.Add(info);
                            MarkPendingDisplay(game, count);
                            AdvancedLogger.Log($"[REAPPLY] {game.Name}: SuccessStory data changed; {count} achievements restored.");
                        }
                        else if (note != null && note.StartsWith("Unexpected error", StringComparison.Ordinal) && MarkReapplyRetry(id))
                        {
                            lock (_reapplyLock) { _pendingReapply.Add(id); }
                            retryScheduled = true;
                        }
                    }
                    else if (_settingsVM.Settings.EnableCustomRunnerTracking && _customRunnerService.HasSavedState(id))
                    {
                        var mode = (CustomRunnerPlatformMode)_settingsVM.Settings.CustomRunnerPlatformMode;
                        var rep = _customRunnerService.SyncGame(game, _settingsVM.Settings.GetActiveRunnerExePaths(), mode, _settingsVM.Settings.CustomRunnerSavesPath);
                        int restored = rep.NewlyUnlocked + rep.RestoredFromState;
                        if (restored > 0)
                        {
                            var info = new RestoredGameInfo { GameId = game.Id, Name = game.Name, Count = restored };
                            restoredItems.Add(info);
                            MarkPendingDisplay(game, restored);
                            AdvancedLogger.Log($"[REAPPLY] {game.Name}: restored {restored} local runner achievements after SuccessStory refresh.");
                        }
                    }
                }
                catch (Exception ex)
                {
                    AdvancedLogger.Log($"[FAIL] Restore after a SuccessStory refresh failed for {id}: {ex.Message}");
                }
            }

            if (retryScheduled)
                _reapplyTimer?.Change(10000, System.Threading.Timeout.Infinite);
            else
            {
                lock (_reapplyLock) { _reapplyRetried.Clear(); }
            }

            if (restoredItems.Count > 0)
            {
                string notifText;
                int totalCount = restoredItems.Sum(i => i.Count);

                if (restoredItems.Count == 1)
                {
                    notifText = string.Format(
                        ResourceProvider.GetString("LOCLocalAchievementsReappliedNotificationSingle"),
                        restoredItems[0].Name,
                        restoredItems[0].Count);
                }
                else
                {
                    string names = string.Join(", ", restoredItems.Take(3).Select(i => i.Name));
                    if (restoredItems.Count > 3) names += $" +{restoredItems.Count - 3}";

                    notifText = string.Format(
                        ResourceProvider.GetString("LOCLocalAchievementsReappliedNotificationMultiple"),
                        totalCount,
                        names);
                }

                PlayniteApi.Notifications.Add(new NotificationMessage(
                    Guid.NewGuid().ToString(),
                    notifText,
                    NotificationType.Info,
                    () => PromptRestartForPending()));

                PlayniteApi.MainView.UIDispatcher.Invoke(() => PromptRestartForRestored(restoredItems));
            }
        }

        private void MarkPendingDisplay(Game game, int count = 0)
        {
            if (game == null) return;
            lock (_pendingDisplayLock)
            {
                if (_pendingDisplay.TryGetValue(game.Id, out var existing))
                {
                    existing.Name = game.Name;
                    if (count > 0) existing.Count = count;
                }
                else
                {
                    _pendingDisplay[game.Id] = new RestoredGameInfo
                    {
                        GameId = game.Id,
                        Name = game.Name,
                        Count = count
                    };
                }
            }
        }

        private List<RestoredGameInfo> PendingDisplayInfos(IEnumerable<Guid> onlyIds = null)
        {
            lock (_pendingDisplayLock)
            {
                var ids = onlyIds == null ? null : new HashSet<Guid>(onlyIds);
                return _pendingDisplay.Values
                    .Where(p => ids == null || ids.Contains(p.GameId))
                    .ToList();
            }
        }

        private void PromptRestartForPending()
        {
            var pending = PendingDisplayInfos();
            if (pending.Count > 0)
            {
                PlayniteApi.MainView.UIDispatcher.Invoke(() => PromptRestartForRestored(pending));
            }
        }

        private void PromptRestartForRestored(List<RestoredGameInfo> items)
        {
            if (_restartPromptOpen) return;
            if (items == null || items.Count == 0) return;

            if (PlayniteApi.Database.Games.Any(g => g.IsRunning))
            {
                AdvancedLogger.Log("[REAPPLY] A game is running; on-screen restart dialog postponed.");
                return;
            }

            _restartPromptOpen = true;
            try
            {
                string promptMessage;
                string promptTitle = ResourceProvider.GetString("LOCLocalAchievementsSyncComplete");

                int totalCount = items.Sum(i => i.Count);

                if (items.Count == 1)
                {
                    var single = items[0];
                    promptMessage = string.Format(
                        ResourceProvider.GetString("LOCLocalAchievementsReappliedPromptSingle"),
                        single.Count,
                        single.Name);
                }
                else
                {
                    string list = string.Join("\n", items.Take(5).Select(i =>
                        $"- {i.Name}: {string.Format(ResourceProvider.GetString("LOCLocalAchievementsAchievementCount"), i.Count)}"));
                    if (items.Count > 5) list += "\n+" + (items.Count - 5);

                    promptMessage = string.Format(
                        ResourceProvider.GetString("LOCLocalAchievementsReappliedPromptMultiple"),
                        list,
                        totalCount);
                }

                var answer = PlayniteApi.Dialogs.ShowMessage(
                    promptMessage,
                    promptTitle,
                    System.Windows.MessageBoxButton.YesNo);

                if (answer == System.Windows.MessageBoxResult.Yes)
                {
                    AdvancedLogger.Log("[REAPPLY] Restarting Playnite so SuccessStory loads the restored achievements.");
                    RestartPlaynite();
                }
            }
            finally
            {
                _restartPromptOpen = false;
            }
        }

        private void RestartPlaynite()
        {
            try
            {
                lock (_pendingDisplayLock)
                {
                    foreach (var info in _pendingDisplay.Values)
                    {
                        var g = PlayniteApi.Database.Games.Get(info.GameId);
                        if (g != null && _syncService.IsSteamToolsGame(g))
                        {
                            _syncService.Sync(g);
                            AdvancedLogger.Log($"[REAPPLY] Pre-restart sync confirmed for {g.Name}.");
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                AdvancedLogger.Log($"[FAIL] Pre-restart sync failed: {ex.Message}");
            }

            var currentProcess = System.Diagnostics.Process.GetCurrentProcess();
            int pid = currentProcess.Id;
            string playniteExe = currentProcess.MainModule.FileName;

            string script = $"$p = Get-Process -Id {pid} -ErrorAction SilentlyContinue; " +
                            "if ($p) { $p.WaitForExit(30000) | Out-Null }; " +
                            "Start-Sleep -Milliseconds 500; " +
                            $"Start-Process -FilePath '{playniteExe.Replace("'", "''")}'";

            System.Diagnostics.ProcessStartInfo restartInfo = new System.Diagnostics.ProcessStartInfo
            {
                FileName = "powershell.exe",
                Arguments = $"-NoProfile -WindowStyle Hidden -Command \"{script}\"",
                WindowStyle = System.Diagnostics.ProcessWindowStyle.Hidden,
                CreateNoWindow = true
            };
            System.Diagnostics.Process.Start(restartInfo);

            RunOnUI(() => System.Windows.Application.Current.Shutdown());
        }

        private void HandlePostUpdate()
        {
            try
            {
                _updateService.CleanupLeftovers();

                var installed = _updateService.GetInstalledVersion();
                if (installed == null) return;

                string current = installed.ToString();
                var settings = _settingsVM.Settings;
                if (settings.LastRunVersion == current) return;

                bool upgraded = !string.IsNullOrEmpty(settings.LastRunVersion);
                settings.LastRunVersion = current;
                SavePluginSettings(settings);

                if (upgraded)
                {
                    PlayniteApi.Notifications.Add(new NotificationMessage(
                        "LocalAchievements.Updated",
                        string.Format(ResourceProvider.GetString("LOCLocalAchievementsUpdated"), current),
                        NotificationType.Info));
                    AdvancedLogger.Log($"[UPDATE] Running version {current}.");
                }
            }
            catch (Exception ex)
            {
                AdvancedLogger.Log("[UPDATE] Post-update handling failed: " + ex.Message);
            }
        }

        private void ScheduleUpdateCheck()
        {
            if (_settingsVM.Settings.UpdatePromptMode == 2) return;

            var token = _disposeCts.Token;
            Task.Run(async () =>
            {
                try
                {
                    await Task.Delay(15000, token);
                    if (!token.IsCancellationRequested) StartUpdateCheck(false);
                }
                catch (OperationCanceledException) { }
            }, token);
        }

        private void ManageMillenniumAddon(Action onUpdated = null)
        {
            MillenniumAddon.Manage(PlayniteApi, () =>
            {
                nonSteam.RefreshAllSnapshots(PlayniteApi, id => _customRunnerService.GetSuccessStoryJsonPath(id));
                onUpdated?.Invoke();
            });
        }

        private void ScheduleAddonUpdateCheck()
        {
            var token = _disposeCts.Token;
            Task.Run(async () =>
            {
                try
                {
                    await Task.Delay(6000, token);
                    if (token.IsCancellationRequested) return;
                    if (!MillenniumAddon.NeedsUpdate()) return;
                    PlayniteApi.Notifications.Add(new NotificationMessage(
                        "LocalAchievements.AddonUpdate",
                        string.Format(Messages.T("AddonUpdateAvailable"), MillenniumAddon.BundledVersion),
                        NotificationType.Info,
                        () => RunOnUI(() => ManageMillenniumAddon())));
                    AdvancedLogger.Log("[NonSteam] Millennium addon update available (v" + MillenniumAddon.BundledVersion + ").");
                }
                catch (OperationCanceledException) { }
                catch (Exception ex)
                {
                    AdvancedLogger.Log("[NonSteam] Addon update check failed: " + AdvancedLogger.FormatException(ex));
                }
            }, token);
        }

        private void StartUpdateCheck(bool interactive)
        {
            Task.Run(() =>
            {
                UpdateCheckResult result;
                try
                {
                    result = _updateService.Check();
                }
                catch (Exception ex)
                {
                    result = new UpdateCheckResult { Status = UpdateStatus.Error, Error = ex.Message };
                }

                PlayniteApi.MainView.UIDispatcher.Invoke(() => HandleUpdateResult(result, interactive));
            });
        }

        private void HandleUpdateResult(UpdateCheckResult result, bool interactive)
        {
            string title = ResourceProvider.GetString("LOCLocalAchievementsUpdateTitle");

            if (result.Status == UpdateStatus.Error)
            {
                AdvancedLogger.Log("[UPDATE] Check failed: " + result.Error);
                if (interactive)
                    PlayniteApi.Dialogs.ShowMessage(string.Format(ResourceProvider.GetString("LOCLocalAchievementsUpdateCheckFailed"), result.Error), title);
                return;
            }

            if (result.Status == UpdateStatus.UpToDate)
            {
                if (interactive)
                    PlayniteApi.Dialogs.ShowMessage(string.Format(ResourceProvider.GetString("LOCLocalAchievementsUpdateUpToDate"), result.Installed), title);
                return;
            }

            var info = result.Info;
            AdvancedLogger.Log($"[UPDATE] Version {info.Version} is available (installed: {result.Installed}).");

            if (!_updateService.IsInstalledCopy(PlayniteApi.Paths.ConfigurationPath))
            {
                AdvancedLogger.Log("[UPDATE] Running from a developer folder; automatic update disabled.");
                if (interactive)
                    PlayniteApi.Dialogs.ShowMessage(string.Format(ResourceProvider.GetString("LOCLocalAchievementsUpdateDevMode"), info.Version), title);
                return;
            }

            if (!interactive && _settingsVM.Settings.UpdatePromptMode == 1)
            {
                AddUpdateNotification(info, result.Installed);
                return;
            }

            PromptUpdate(info, result.Installed, true);
        }

        private void AddUpdateNotification(UpdateInfo info, Version installed)
        {
            PlayniteApi.Notifications.Add(new NotificationMessage(
                "LocalAchievements.Update." + info.Tag,
                string.Format(ResourceProvider.GetString("LOCLocalAchievementsUpdateNotification"), installed, info.Version),
                NotificationType.Info,
                () => PromptUpdate(info, installed, false)));
        }

        private void PromptUpdate(UpdateInfo info, Version installed, bool offerNotificationOnDecline)
        {
            string notes = string.IsNullOrWhiteSpace(info.Notes) ? ResourceProvider.GetString("LOCLocalAchievementsUpdateNoNotes") : info.Notes;

            var answer = PlayniteApi.Dialogs.ShowMessage(
                string.Format(ResourceProvider.GetString("LOCLocalAchievementsUpdatePrompt"), installed, info.Version, notes),
                ResourceProvider.GetString("LOCLocalAchievementsUpdateTitle"),
                System.Windows.MessageBoxButton.YesNo);

            if (answer == System.Windows.MessageBoxResult.Yes)
            {
                InstallUpdate(info);
            }
            else if (offerNotificationOnDecline)
            {
                AddUpdateNotification(info, installed);
            }
        }

        private void InstallUpdate(UpdateInfo info)
        {
            string title = ResourceProvider.GetString("LOCLocalAchievementsUpdateTitle");

            if (PlayniteApi.Database.Games.Any(g => g.IsRunning))
            {
                PlayniteApi.Dialogs.ShowMessage(ResourceProvider.GetString("LOCLocalAchievementsUpdateGameRunning"), title);
                return;
            }

            string error = null;
            bool cancelled = false;

            PlayniteApi.Dialogs.ActivateGlobalProgress((progress) =>
            {
                try
                {
                    string package = _updateService.DownloadAndVerify(info, progress.CancelToken);
                    _updateService.Install(package, info);
                }
                catch (OperationCanceledException)
                {
                    cancelled = true;
                }
                catch (Exception ex)
                {
                    error = ex is UpdateException ? ex.Message : ex.GetType().Name + ": " + ex.Message;
                }
            }, new GlobalProgressOptions(ResourceProvider.GetString("LOCLocalAchievementsUpdateDownloading"), true));

            if (cancelled)
            {
                AdvancedLogger.Log("[UPDATE] Cancelled by the user.");
                return;
            }

            if (error != null)
            {
                AdvancedLogger.Log("[FAIL] Update to " + info.Version + " failed: " + error);

                var open = PlayniteApi.Dialogs.ShowMessage(
                    string.Format(ResourceProvider.GetString("LOCLocalAchievementsUpdateFailed"), error),
                    title,
                    System.Windows.MessageBoxButton.YesNo);

                if (open == System.Windows.MessageBoxResult.Yes)
                {
                    string url = string.IsNullOrEmpty(info.ReleaseUrl) ? "https://github.com/uWaazy/Local-Achievements-Playnite/releases" : info.ReleaseUrl;
                    try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url) { UseShellExecute = true }); }
                    catch (Exception ex) { AdvancedLogger.Log("[UPDATE] Could not open the release page: " + ex.Message); }
                }
                return;
            }

            AdvancedLogger.Log("[UPDATE] Installed version " + info.Version + " (restart required).");

            var restart = PlayniteApi.Dialogs.ShowMessage(
                string.Format(ResourceProvider.GetString("LOCLocalAchievementsUpdateDone"), info.Version),
                title,
                System.Windows.MessageBoxButton.YesNo);

            if (restart == System.Windows.MessageBoxResult.Yes)
            {
                RestartPlaynite();
            }
        }

        private void SyncPlaytimeFromMenu(GameMenuItemActionArgs context)
        {
            int synced = 0, skipped = 0, none = 0;
            bool syncAll = _settingsVM.Settings.SyncAllSteamGamesPlaytime;

            PlayniteApi.Dialogs.ActivateGlobalProgress((progress) =>
            {
                progress.ProgressMaxValue = context.Games.Count;
                foreach (var game in context.Games)
                {
                    progress.Text = string.Format(ResourceProvider.GetString("LOCLocalAchievementsReadingData"), game.Name);

                    if ((syncAll && game.PluginId == SteamPluginId) || _syncService.IsSteamToolsGame(game))
                    {
                        switch (_playtimeService.Sync(game))
                        {
                            case PlaytimeSyncResult.Synced: synced++; break;
                            case PlaytimeSyncResult.SkippedNotHigher: skipped++; break;
                            default: none++; break;
                        }
                    }
                    else none++;
                    progress.CurrentProgressValue++;
                }
            }, new GlobalProgressOptions(ResourceProvider.GetString("LOCLocalAchievementsPlaytimeProgress")));

            PlayniteApi.Dialogs.ShowMessage(
                string.Format(ResourceProvider.GetString("LOCLocalAchievementsPlaytimeResult"), synced, skipped, none),
                ResourceProvider.GetString("LOCLocalAchievementsPlaytimeTitle"));
        }

        private void SyncAllSteamPlaytimeFromSettings()
        {
            string title = ResourceProvider.GetString("LOCLocalAchievementsPlaytimeTitle");
            if (!_settingsVM.Settings.SyncAllSteamGamesPlaytime)
            {
                PlayniteApi.Dialogs.ShowMessage(ResourceProvider.GetString("LOCLocalAchievementsSettingsSyncAllDisabled"), title);
                return;
            }

            var steamGames = PlayniteApi.Database.Games
                .Where(g => g.PluginId == SteamPluginId && !string.IsNullOrEmpty(g.GameId))
                .ToList();

            int synced = 0, skipped = 0, none = 0, achUnlocked = 0, progressBars = 0;

            PlayniteApi.Dialogs.ActivateGlobalProgress((progress) =>
            {
                progress.ProgressMaxValue = steamGames.Count;
                foreach (var game in steamGames)
                {
                    if (progress.CancelToken.IsCancellationRequested) break;
                    progress.Text = string.Format(ResourceProvider.GetString("LOCLocalAchievementsReadingData"), game.Name);

                    switch (_playtimeService.Sync(game))
                    {
                        case PlaytimeSyncResult.Synced: synced++; break;
                        case PlaytimeSyncResult.SkippedNotHigher: skipped++; break;
                        default: none++; break;
                    }

                    if (_syncService.IsSteamToolsGame(game))
                    {
                        int unlockedCount = _syncService.Sync(game, out _, out int progCount);
                        achUnlocked += unlockedCount;
                        progressBars += progCount;
                        if (unlockedCount > 0) MarkPendingDisplay(game, unlockedCount);
                    }

                    progress.CurrentProgressValue++;
                }
            }, new GlobalProgressOptions(ResourceProvider.GetString("LOCLocalAchievementsPlaytimeProgress"), true));

            AdvancedLogger.Log($"[HORAS] Biblioteca Steam ({steamGames.Count} jogos): {synced} atualizados, {skipped} ignorados, {none} sem tempo na Steam (conquistas: +{achUnlocked}, progresso: {progressBars}).");

            string resultMsg = string.Format(ResourceProvider.GetString("LOCLocalAchievementsPlaytimeResult"), synced, skipped, none);
            if (achUnlocked > 0 || progressBars > 0)
            {
                string extra = string.Format(ResourceProvider.GetString("LOCLocalAchievementsProgressRestartPrompt"), progressBars + achUnlocked);
                var answer = PlayniteApi.Dialogs.ShowMessage(resultMsg + "\n\n" + extra, title, System.Windows.MessageBoxButton.YesNo);
                if (answer == System.Windows.MessageBoxResult.Yes) RestartPlaynite();
            }
            else
            {
                PlayniteApi.Dialogs.ShowMessage(resultMsg, title);
            }
        }

        private void SyncCustomRunnerFromSettings()
        {
            string title = ResourceProvider.GetString("LOCLocalAchievementsRunnerMenuSection");
            try
            {
                if (!_settingsVM.Settings.EnableCustomRunnerTracking)
                {
                    PlayniteApi.Dialogs.ShowMessage(ResourceProvider.GetString("LOCLocalAchievementsRunnerDisabled"), title);
                    return;
                }

                var exePaths = _settingsVM.Settings.GetActiveRunnerExePaths();
                var targets = PlayniteApi.Database.Games
                    .Where(g => _customRunnerService.MatchesConfiguredRunner(g, exePaths) || _customRunnerService.HasSavedState(g.Id))
                    .ToList();

                if (targets.Count == 0)
                {
                    var selected = PlayniteApi.MainView.SelectedGames?.FirstOrDefault();
                    if (selected != null) targets.Add(selected);
                }

                if (targets.Count == 0)
                {
                    PlayniteApi.Dialogs.ShowMessage(ResourceProvider.GetString("LOCLocalAchievementsRunnerNoGameFound"), title);
                    return;
                }

                RunCustomRunnerSync(targets, title);
            }
            catch (Exception ex)
            {
                AdvancedLogger.Log($"[RAGE9] SyncCustomRunnerFromSettings failed: {ex.Message}");
                PlayniteApi.Dialogs.ShowErrorMessage(ex.Message, title);
            }
        }

        private void SyncCustomRunnerFromMenu(GameMenuItemActionArgs context)
        {
            var games = context.Games?.Where(g => g != null).ToList();
            if (games == null || games.Count == 0) return;

            string title = ResourceProvider.GetString("LOCLocalAchievementsRunnerMenuSection");
            RunCustomRunnerSync(games, title);
        }

        private void RunCustomRunnerSync(List<Game> games, string title)
        {
            var mode = (CustomRunnerPlatformMode)_settingsVM.Settings.CustomRunnerPlatformMode;
            var exePaths = _settingsVM.Settings.GetActiveRunnerExePaths();
            int totalNew = 0;
            int totalRestored = 0;
            int totalUnlocked = 0;
            int totalCount = 0;
            string platform = "";
            string lastError = null;

            PlayniteApi.Dialogs.ActivateGlobalProgress((progress) =>
            {
                progress.ProgressMaxValue = games.Count;
                foreach (var game in games)
                {
                    if (progress.CancelToken.IsCancellationRequested) break;
                    progress.Text = string.Format(ResourceProvider.GetString("LOCLocalAchievementsReadingData"), game.Name);

                    var rep = _customRunnerService.SyncGame(game, exePaths, mode, _settingsVM.Settings.CustomRunnerSavesPath);
                    if (!string.IsNullOrEmpty(rep.Error))
                    {
                        lastError = $"{game.Name}: {rep.Error}";
                    }
                    else
                    {
                        totalNew += rep.NewlyUnlocked;
                        totalRestored += rep.RestoredFromState;
                        totalUnlocked += rep.TotalUnlocked;
                        totalCount += rep.TotalAchievements;
                        platform = rep.DetectedPlatform;
                        if (rep.NewlyUnlocked + rep.RestoredFromState > 0)
                            MarkPendingDisplay(game, rep.NewlyUnlocked + rep.RestoredFromState);
                    }

                    progress.CurrentProgressValue++;
                }
            }, new GlobalProgressOptions(ResourceProvider.GetString("LOCLocalAchievementsSyncProgress"), true));

            if (totalCount == 0 && !string.IsNullOrEmpty(lastError))
            {
                PlayniteApi.Dialogs.ShowErrorMessage(lastError, title);
                return;
            }

            int totalApplied = totalNew + totalRestored;
            string summary = string.Format(
                ResourceProvider.GetString("LOCLocalAchievementsRunnerSyncResult"),
                platform,
                totalUnlocked,
                totalCount,
                totalNew,
                totalRestored);

            if (totalApplied > 0)
            {
                var answer = PlayniteApi.Dialogs.ShowMessage(
                    summary + "\n\n" + string.Format(ResourceProvider.GetString("LOCLocalAchievementsRestartPrompt"), totalApplied),
                    title,
                    System.Windows.MessageBoxButton.YesNo);

                if (answer == System.Windows.MessageBoxResult.Yes)
                    RestartPlaynite();
            }
            else
            {
                PlayniteApi.Dialogs.ShowMessage(summary, title);
            }
        }

        private void OpenCustomRunnerViewerFromMenu(GameMenuItemActionArgs context)
        {
            var game = context.Games?.FirstOrDefault();
            if (game == null) return;

            var mode = (CustomRunnerPlatformMode)_settingsVM.Settings.CustomRunnerPlatformMode;
            var viewer = new CustomRunnerAchievementsViewer(
                PlayniteApi,
                _customRunnerService,
                game,
                _settingsVM.Settings.GetActiveRunnerExePaths(),
                _settingsVM.Settings.CustomRunnerSavesPath,
                mode,
                () => MarkPendingDisplay(game));

            viewer.ShowDialog();
        }

        private void EditPlaytimeFromMenu(GameMenuItemActionArgs context)
        {
            var game = context.Games.FirstOrDefault();
            if (game == null || game.PluginId != SteamPluginId || string.IsNullOrEmpty(game.GameId)) return;

            string title = ResourceProvider.GetString("LOCLocalAchievementsPlaytimeTitle");
            ulong currentMinutes = _playtimeService.GetSteamPlaytimeMinutes(game) ?? (game.Playtime / 60UL);

            if (!PromptHoursMinutesDialog(game.Name, title, currentMinutes, out ulong totalMinutes))
                return;

            ApplyPlaytimeToSteam(game, totalMinutes, title);
        }

        private void PushPlaytimeToSteamFromMenu(GameMenuItemActionArgs context)
        {
            var game = context.Games.FirstOrDefault();
            if (game == null || game.PluginId != SteamPluginId || string.IsNullOrEmpty(game.GameId)) return;

            string title = ResourceProvider.GetString("LOCLocalAchievementsPlaytimeTitle");

            if (!_syncService.IsSteamToolsGame(game))
            {
                PlayniteApi.Dialogs.ShowMessage(
                    string.Format(ResourceProvider.GetString("LOCLocalAchievementsPushPlaytimeNotSteamTools"), game.Name),
                    title);
                return;
            }

            ulong totalMinutes = (ulong)Math.Round(game.Playtime / 60.0, MidpointRounding.AwayFromZero);
            ulong hours = totalMinutes / 60UL;
            ulong mins = totalMinutes % 60UL;

            var confirm = PlayniteApi.Dialogs.ShowMessage(
                string.Format(ResourceProvider.GetString("LOCLocalAchievementsPushPlaytimeConfirm"), game.Name, hours, mins, totalMinutes),
                title,
                System.Windows.MessageBoxButton.YesNo);

            if (confirm != System.Windows.MessageBoxResult.Yes) return;

            ApplyPlaytimeToSteam(game, totalMinutes, title);
        }

        private void ApplyPlaytimeToSteam(Game game, ulong totalMinutes, string title)
        {
            if (PlayniteApi.Database.Games.Any(g => g.IsRunning))
            {
                PlayniteApi.Dialogs.ShowMessage(ResourceProvider.GetString("LOCLocalAchievementsEditPlaytimeGameRunning"), title);
                return;
            }

            bool restartSteam = false;
            if (_playtimeService.IsSteamRunning())
            {
                var choice = PlayniteApi.Dialogs.ShowMessage(
                    ResourceProvider.GetString("LOCLocalAchievementsEditPlaytimeRestartSteamPrompt"),
                    title,
                    System.Windows.MessageBoxButton.YesNoCancel);

                if (choice == System.Windows.MessageBoxResult.Cancel) return;
                restartSteam = choice == System.Windows.MessageBoxResult.Yes;
            }

            bool ok = false;
            string error = null;
            bool steamStillRunning = false;

            if (restartSteam)
            {
                PlayniteApi.Dialogs.ActivateGlobalProgress((progress) =>
                {
                    ok = _playtimeService.RestartSteamAndApply(game, totalMinutes, out error);
                }, new GlobalProgressOptions(ResourceProvider.GetString("LOCLocalAchievementsEditPlaytimeRestartingSteam")));
            }
            else
            {
                ok = _playtimeService.SetSteamPlaytime(game, totalMinutes, out error, out steamStillRunning);
            }

            if (ok)
            {
                ulong hours = totalMinutes / 60UL;
                ulong mins = totalMinutes % 60UL;
                string message = string.Format(
                    ResourceProvider.GetString("LOCLocalAchievementsEditPlaytimeDone"),
                    game.Name,
                    hours,
                    mins,
                    totalMinutes);

                if (steamStillRunning)
                    message += ResourceProvider.GetString("LOCLocalAchievementsEditPlaytimeRestartSteam");

                PlayniteApi.Dialogs.ShowMessage(message, title);
            }
            else
            {
                PlayniteApi.Dialogs.ShowErrorMessage(
                    string.Format(ResourceProvider.GetString("LOCLocalAchievementsEditPlaytimeFailed"), error),
                    title);
            }
        }

        private bool PromptHoursMinutesDialog(string gameName, string title, ulong initialMinutes, out ulong totalMinutes)
        {
            ulong resultMinutes = 0;
            bool confirmed = false;

            var window = PlayniteApi.Dialogs.CreateWindow(new WindowCreationOptions
            {
                ShowMinimizeButton = false,
                ShowMaximizeButton = false
            });
            window.Title = title;
            window.SizeToContent = System.Windows.SizeToContent.WidthAndHeight;
            window.ResizeMode = System.Windows.ResizeMode.NoResize;
            window.WindowStartupLocation = System.Windows.WindowStartupLocation.CenterOwner;
            window.Owner = PlayniteApi.Dialogs.GetCurrentAppWindow();

            var header = new System.Windows.Controls.TextBlock
            {
                Text = string.Format(ResourceProvider.GetString("LOCLocalAchievementsEditPlaytimePrompt"), gameName),
                Margin = new System.Windows.Thickness(0, 0, 0, 12),
                TextWrapping = System.Windows.TextWrapping.Wrap,
                MaxWidth = 340
            };

            var hoursLabel = new System.Windows.Controls.TextBlock
            {
                Text = ResourceProvider.GetString("LOCLocalAchievementsEditPlaytimeHoursLabel"),
                VerticalAlignment = System.Windows.VerticalAlignment.Center,
                Margin = new System.Windows.Thickness(0, 0, 8, 0)
            };

            var hoursBox = new System.Windows.Controls.TextBox
            {
                Text = (initialMinutes / 60UL).ToString(System.Globalization.CultureInfo.InvariantCulture),
                Width = 80,
                Padding = new System.Windows.Thickness(6, 4, 6, 4),
                Margin = new System.Windows.Thickness(0, 0, 16, 0)
            };

            var minutesLabel = new System.Windows.Controls.TextBlock
            {
                Text = ResourceProvider.GetString("LOCLocalAchievementsEditPlaytimeMinutesLabel"),
                VerticalAlignment = System.Windows.VerticalAlignment.Center,
                Margin = new System.Windows.Thickness(0, 0, 8, 0)
            };

            var minutesBox = new System.Windows.Controls.TextBox
            {
                Text = (initialMinutes % 60UL).ToString(System.Globalization.CultureInfo.InvariantCulture),
                Width = 60,
                Padding = new System.Windows.Thickness(6, 4, 6, 4)
            };

            var inputsRow = new System.Windows.Controls.StackPanel
            {
                Orientation = System.Windows.Controls.Orientation.Horizontal,
                Margin = new System.Windows.Thickness(0, 0, 0, 16)
            };
            inputsRow.Children.Add(hoursLabel);
            inputsRow.Children.Add(hoursBox);
            inputsRow.Children.Add(minutesLabel);
            inputsRow.Children.Add(minutesBox);

            var saveBtn = new System.Windows.Controls.Button
            {
                Content = ResourceProvider.GetString("LOCLocalAchievementsEditPlaytimeSave"),
                IsDefault = true,
                MinWidth = 85,
                Padding = new System.Windows.Thickness(12, 5, 12, 5),
                Margin = new System.Windows.Thickness(0, 0, 8, 0)
            };
            saveBtn.Click += (s, e) =>
            {
                if (!ulong.TryParse((hoursBox.Text ?? "").Trim(), out ulong h)
                    || !ulong.TryParse((minutesBox.Text ?? "").Trim(), out ulong m)
                    || m >= 60
                    || h > 100000)
                {
                    PlayniteApi.Dialogs.ShowErrorMessage(ResourceProvider.GetString("LOCLocalAchievementsEditPlaytimeInvalid"), title);
                    return;
                }

                resultMinutes = (h * 60UL) + m;
                confirmed = true;
                window.DialogResult = true;
                window.Close();
            };

            var cancelBtn = new System.Windows.Controls.Button
            {
                Content = ResourceProvider.GetString("LOCLocalAchievementsEditPlaytimeCancel"),
                IsCancel = true,
                MinWidth = 85,
                Padding = new System.Windows.Thickness(12, 5, 12, 5)
            };

            var buttonsRow = new System.Windows.Controls.StackPanel
            {
                Orientation = System.Windows.Controls.Orientation.Horizontal,
                HorizontalAlignment = System.Windows.HorizontalAlignment.Right
            };
            buttonsRow.Children.Add(saveBtn);
            buttonsRow.Children.Add(cancelBtn);

            var root = new System.Windows.Controls.StackPanel
            {
                Margin = new System.Windows.Thickness(18)
            };
            root.Children.Add(header);
            root.Children.Add(inputsRow);
            root.Children.Add(buttonsRow);

            window.Content = root;
            window.Loaded += (s, e) =>
            {
                hoursBox.Focus();
                hoursBox.SelectAll();
            };

            window.ShowDialog();
            totalMinutes = resultMinutes;
            return confirmed;
        }

        private void SyncAchievementsFromMenu(GameMenuItemActionArgs context)
        {
            var gameToRefresh = context.Games.FirstOrDefault();
            int totalUpdated = 0;
            int totalProgress = 0;
            var failures = new List<string>();

            PlayniteApi.Dialogs.ActivateGlobalProgress((progress) =>
            {
                progress.ProgressMaxValue = context.Games.Count;

                foreach (var game in context.Games)
                {
                    progress.Text = string.Format(ResourceProvider.GetString("LOCLocalAchievementsReadingData"), game.Name);

                    VerificarEAdicionarTagSteamTools(game);

                    if (_syncService.IsSteamToolsGame(game))
                    {
                        int count = _syncService.Sync(game, out string reason, out int progCount);
                        totalProgress += progCount;
                        if (count > 0)
                        {
                            game.Modified = DateTime.Now;
                            PlayniteApi.Database.Games.Update(game);
                            totalUpdated += count;
                            MarkPendingDisplay(game, count);
                        }
                        else if (progCount == 0 && !string.IsNullOrEmpty(reason))
                        {
                            failures.Add($"{game.Name}: {reason}");
                        }
                    }
                    else
                    {
                        string notSupported = $"Not a Steam Tools game (no stplug-in\\{game.GameId}.lua found, or not from the Steam library).";
                        AdvancedLogger.Log($"[SKIP] {game.Name}: {notSupported}");
                        failures.Add($"{game.Name}: {notSupported}");
                    }
                    progress.CurrentProgressValue++;
                }
            }, new GlobalProgressOptions(ResourceProvider.GetString("LOCLocalAchievementsSyncProgress")));

            if (totalUpdated > 0)
            {
                string promptMessage = string.Format(ResourceProvider.GetString("LOCLocalAchievementsRestartPrompt"), totalUpdated);
                string promptTitle = ResourceProvider.GetString("LOCLocalAchievementsSyncComplete");

                var result = PlayniteApi.Dialogs.ShowMessage(
                    promptMessage,
                    promptTitle,
                    System.Windows.MessageBoxButton.YesNo
                );

                if (result == System.Windows.MessageBoxResult.Yes)
                {
                    RestartPlaynite();
                }
                else
                {
                    Task.Run(async () =>
                    {
                        await Task.Delay(2000);
                        RefreshPlayniteUI(gameToRefresh);
                    });
                }
            }
            else if (totalProgress > 0)
            {
                var answer = PlayniteApi.Dialogs.ShowMessage(
                    string.Format(ResourceProvider.GetString("LOCLocalAchievementsProgressRestartPrompt"), totalProgress),
                    ResourceProvider.GetString("LOCLocalAchievementsSyncComplete"),
                    System.Windows.MessageBoxButton.YesNo);

                if (answer == System.Windows.MessageBoxResult.Yes)
                {
                    RestartPlaynite();
                }
            }
            else if (PendingDisplayInfos(context.Games.Select(g => g.Id)).Count > 0)
            {
                PromptRestartForRestored(PendingDisplayInfos(context.Games.Select(g => g.Id)));
            }
            else if (failures.Count > 0)
            {
                string details = string.Join("\n\n", failures.Take(5).Select(f => f.Length > 400 ? f.Substring(0, 400) + "..." : f));
                PlayniteApi.Dialogs.ShowMessage(
                    string.Format(ResourceProvider.GetString("LOCLocalAchievementsSyncNothing"), details),
                    ResourceProvider.GetString("LOCLocalAchievementsSteamToolsTitle")
                );
            }
            else
            {
                PlayniteApi.Dialogs.ShowMessage(
                    ResourceProvider.GetString("LOCLocalAchievementsUpToDate"),
                    ResourceProvider.GetString("LOCLocalAchievementsSteamToolsTitle")
                );
            }
        }

        public override void OnLibraryUpdated(OnLibraryUpdatedEventArgs args)
        {
            try
            {
                var steamGames = PlayniteApi.Database.Games.Where(g => g.PluginId == SteamPluginId);

                foreach (var game in steamGames)
                {
                    VerificarEAdicionarTagSteamTools(game);

                    if ((_settingsVM.Settings.AutoSyncPlaytime && _syncService.IsSteamToolsGame(game))
                        || _settingsVM.Settings.SyncAllSteamGamesPlaytime)
                    {
                        _playtimeService.Sync(game);
                    }
                }
            }
            catch (Exception ex)
            {
                logger.Error(ex, "Erro durante a varredura OnLibraryUpdated.");
            }
        }

        private void VerificarEAdicionarTagSteamTools(Game game)
        {
            if (_syncService.IsSteamToolsGame(game))
            {
                RunOnUI(() =>
                {
                    Tag steamToolsTag = PlayniteApi.Database.Tags.FirstOrDefault(t => t.Name == "Steam Tools");
                    if (steamToolsTag == null)
                    {
                        steamToolsTag = new Tag { Name = "Steam Tools" };
                        PlayniteApi.Database.Tags.Add(steamToolsTag);
                    }

                    if (game.TagIds == null)
                    {
                        game.TagIds = new List<Guid>();
                    }

                    if (!game.TagIds.Contains(steamToolsTag.Id))
                    {
                        game.TagIds.Add(steamToolsTag.Id);
                        PlayniteApi.Database.Games.Update(game);
                        AdvancedLogger.Log($"[TAG] Tag 'Steam Tools' adicionada automaticamente ao jogo {game.Name}.");
                    }
                });
            }
        }

        public override void OnGameStarting(OnGameStartingEventArgs args)
        {
            try
            {
                bool isSteamLaunch = args.Game?.PluginId == SteamPluginId
                    || (args.SourceAction?.Type == GameActionType.URL
                        && (args.SourceAction.Path ?? "").StartsWith("steam://", StringComparison.OrdinalIgnoreCase));

                if (nonSteam.TryPrepareExtraActionRoute(PlayniteApi, args.Game, args.SourceAction, out Services.NonSteam.Link link, out Launch resolved))
                {
                    args.CancelStartup = true;
                    isSteamLaunch = true;
                    AdvancedLogger.Log($"[NonSteam] Routing extra action '{args.SourceAction?.Name}' via Steam shortcut {link.Id}.");
                    if (!_settingsVM.Settings.ShowSteamLaunchAnimation)
                        SteamSplashSuppressor.SuppressBriefly(_disposeCts.Token);

                    RedirectExtraActionThroughSteam(args.Game, link, resolved);
                    return;
                }

                nonSteam.Check(args.Game, args.SourceAction);

                if (isSteamLaunch && !_settingsVM.Settings.ShowSteamLaunchAnimation)
                    SteamSplashSuppressor.SuppressBriefly(_disposeCts.Token);
            }
            catch (Exception ex)
            {
                args.CancelStartup = true;
                AdvancedLogger.Log("[NonSteam] Launch check failed: " + AdvancedLogger.FormatException(ex));
                PlayniteApi.Dialogs.ShowErrorMessage(ex is InvalidOperationException ? ex.Message : Messages.T("Invalid"), Messages.T("Title"));
            }
        }

        private void RedirectExtraActionThroughSteam(Game game, Services.NonSteam.Link link, Launch resolved)
        {
            var gameId = game.Id;
            var managedPath = link.Managed.Path;
            var watchDir = resolved.Watch;
            var token = _disposeCts.Token;

            Task.Run(async () =>
            {
                try
                {
                    await Task.Delay(250, token);
                    if (token.IsCancellationRequested) return;

                    var toggled = new List<GameAction>();
                    GameAction managed = null;
                    string prevTracking = null;

                    RunOnUI(() =>
                    {
                        var dbGame = PlayniteApi.Database.Games.Get(gameId);
                        if (dbGame?.GameActions == null) return;

                        managed = dbGame.GameActions.FirstOrDefault(a => a.Type == GameActionType.URL && a.Path == managedPath);
                        if (managed == null) return;

                        prevTracking = managed.TrackingPath;
                        foreach (var a in dbGame.GameActions)
                        {
                            if (!ReferenceEquals(a, managed) && a.IsPlayAction)
                            {
                                a.IsPlayAction = false;
                                toggled.Add(a);
                            }
                        }

                        managed.IsPlayAction = true;
                        if (!string.IsNullOrWhiteSpace(watchDir) && Directory.Exists(watchDir))
                            managed.TrackingPath = watchDir;

                        PlayniteApi.StartGame(gameId);
                    });

                    if (managed == null) return;

                    await Task.Delay(2000, token);

                    RunOnUI(() =>
                    {
                        managed.TrackingPath = prevTracking;
                        foreach (var a in toggled) a.IsPlayAction = true;
                    });
                }
                catch (OperationCanceledException) { }
                catch (Exception ex)
                {
                    AdvancedLogger.Log("[NonSteam] Extra action redirect failed: " + AdvancedLogger.FormatException(ex));
                }
            }, token);
        }

        public override void OnGameStarted(OnGameStartedEventArgs args)
        {
            if (args.Game.PluginId == SteamPluginId && _syncService.IsSteamToolsGame(args.Game))
            {
                AdvancedLogger.Log($"[DISFARCE ATIVADO] Escondendo {args.Game.Name} do SuccessStory...");
                args.Game.PluginId = Guid.Empty;
                PlayniteApi.Database.Games.Update(args.Game);
            }
        }

        public override void OnGameStopped(OnGameStoppedEventArgs args)
        {
            if (args.Game.PluginId != SteamPluginId && !_syncService.IsSteamToolsGame(args.Game))
            {
                shortcutTimes.Queue();
                var token = _disposeCts.Token;
                Task.Run(async () =>
                {
                    try
                    {
                        var link = nonSteam.Read(args.Game.Id);
                        if (link == null || (!link.Record && !link.Snapshot)) return;
                        await Task.Delay(6000, token);
                        nonSteam.Stopped(args.Game, args.ElapsedSeconds, _customRunnerService.GetSuccessStoryJsonPath(args.Game.Id));
                    }
                    catch (OperationCanceledException) { }
                    catch (Exception ex) { AdvancedLogger.Log("[NonSteam] Stop session failed: " + AdvancedLogger.FormatException(ex)); }
                }, token);
            }
            if (args.Game.PluginId == Guid.Empty && _syncService.IsSteamToolsGame(args.Game))
            {
                var token = _disposeCts.Token;
                Task.Run(async () =>
                {
                    try
                    {
                        await Task.Delay(3000, token);
                        if (token.IsCancellationRequested) return;

                        AdvancedLogger.Log($"[DISFARCE REMOVIDO] Injetando dados reais em {args.Game.Name}...");

                        RunOnUI(() =>
                        {
                            args.Game.PluginId = SteamPluginId;
                            PlayniteApi.Database.Games.Update(args.Game);
                        });

                        int count = _syncService.Sync(args.Game);

                        if (count > 0)
                        {
                            MarkPendingDisplay(args.Game, count);

                            string notifText = string.Format(ResourceProvider.GetString("LOCLocalAchievementsTrackerNotification"), count, args.Game.Name);

                            PlayniteApi.Notifications.Add(new NotificationMessage(
                                Guid.NewGuid().ToString(),
                                notifText,
                                NotificationType.Info
                            ));

                            RefreshPlayniteUI(args.Game);
                        }
                    }
                    catch (OperationCanceledException) { }
                    catch (Exception ex)
                    {
                        AdvancedLogger.Log($"[FAIL] OnGameStopped failed for {args.Game?.Name}: {ex.Message}");
                    }
                }, token);
            }
            else if (_settingsVM.Settings.EnableCustomRunnerTracking
                && args.Game != null
                && (_customRunnerService.MatchesConfiguredRunner(args.Game, _settingsVM.Settings.GetActiveRunnerExePaths())
                    || _customRunnerService.HasSavedState(args.Game.Id)))
            {
                var token = _disposeCts.Token;
                Task.Run(async () =>
                {
                    try
                    {
                        await Task.Delay(3000, token);
                        if (token.IsCancellationRequested) return;

                        var mode = (CustomRunnerPlatformMode)_settingsVM.Settings.CustomRunnerPlatformMode;
                        var rep = _customRunnerService.SyncGame(args.Game, _settingsVM.Settings.GetActiveRunnerExePaths(), mode, _settingsVM.Settings.CustomRunnerSavesPath);
                        int applied = rep.NewlyUnlocked + rep.RestoredFromState;
                        if (applied > 0)
                        {
                            MarkPendingDisplay(args.Game, applied);
                            string notifText = string.Format(ResourceProvider.GetString("LOCLocalAchievementsTrackerNotification"), applied, args.Game.Name);
                            PlayniteApi.Notifications.Add(new NotificationMessage(Guid.NewGuid().ToString(), notifText, NotificationType.Info, () => PromptRestartForPending()));
                        }
                    }
                    catch (OperationCanceledException) { }
                    catch (Exception ex)
                    {
                        AdvancedLogger.Log($"[RAGE9] OnGameStopped sync failed for {args.Game?.Name}: {ex.Message}");
                    }
                }, token);
            }
        }

        public override void OnApplicationStarted(OnApplicationStartedEventArgs args)
        {
            shortcutTimes.Queue();
            var repairToken = _disposeCts.Token;
            Task.Run(() =>
            {
                try
                {
                    nonSteam.RepairLaunches(PlayniteApi,
                        game => game.PluginId != SteamPluginId && !_syncService.IsSteamToolsGame(game), repairToken);
                }
                catch (Exception ex) { AdvancedLogger.Log("[NonSteam] Launch repair scan: " + AdvancedLogger.FormatException(ex)); }
            }, repairToken);
            PlayniteApi.Database.Games.ItemCollectionChanged += Games_ItemCollectionChanged;

            AdvancedLogger.Log($"[STARTUP] Local Achievements {PluginInfo.Version}");
            StartSuccessStoryWatcher();
            HandlePostUpdate();
            ScheduleUpdateCheck();
            ScheduleAddonUpdateCheck();

            if (!_settingsVM.Settings.EnableAutoSyncOnStartup && !_settingsVM.Settings.SyncAllSteamGamesPlaytime) return;

            var token = _disposeCts.Token;
            Task.Run(async () =>
            {
                try
                {
                    await Task.Delay(8000, token);
                    if (token.IsCancellationRequested) return;

                    var steamGames = PlayniteApi.Database.Games
                        .Where(g => g.PluginId == SteamPluginId)
                        .ToList();

                    int checkedGames = 0, updatedGames = 0, gamesWithNotes = 0, progressGames = 0, totalProgressBars = 0;

                    foreach (var game in steamGames)
                    {
                        if (token.IsCancellationRequested) return;

                        if (_settingsVM.Settings.EnableAutoSyncOnStartup)
                        {
                            VerificarEAdicionarTagSteamTools(game);

                            if (_syncService.IsSteamToolsGame(game))
                            {
                                checkedGames++;
                                int count = _syncService.Sync(game, out string note, out int progCount);
                                if (note != null) gamesWithNotes++;
                                if (count > 0)
                                {
                                    updatedGames++;
                                    MarkPendingDisplay(game, count);
                                }
                                if (progCount > 0)
                                {
                                    progressGames++;
                                    totalProgressBars += progCount;
                                }
                            }
                        }

                        if ((_settingsVM.Settings.EnableAutoSyncOnStartup && _settingsVM.Settings.AutoSyncPlaytime && _syncService.IsSteamToolsGame(game))
                            || _settingsVM.Settings.SyncAllSteamGamesPlaytime)
                        {
                            _playtimeService.Sync(game);
                        }
                    }

                    if (_settingsVM.Settings.EnableAutoSyncOnStartup)
                        AdvancedLogger.Log($"[STARTUP] {PluginInfo.Version}: checked {checkedGames} Steam Tools games, {updatedGames} updated, {progressGames} with progress ({totalProgressBars} bars), {gamesWithNotes} with notes (only changes are logged per game).");

                    if (totalProgressBars > 0)
                    {
                        string progNotif = string.Format(
                            ResourceProvider.GetString("LOCLocalAchievementsProgressUpdatedNotification"),
                            totalProgressBars,
                            progressGames);

                        PlayniteApi.Notifications.Add(new NotificationMessage(
                            "LocalAchievements.ProgressUpdated",
                            progNotif,
                            NotificationType.Info,
                            () =>
                            {
                                var answer = PlayniteApi.Dialogs.ShowMessage(
                                    string.Format(ResourceProvider.GetString("LOCLocalAchievementsProgressRestartPrompt"), totalProgressBars),
                                    ResourceProvider.GetString("LOCLocalAchievementsSyncComplete"),
                                    System.Windows.MessageBoxButton.YesNo);

                                if (answer == System.Windows.MessageBoxResult.Yes)
                                    RestartPlaynite();
                            }));
                    }

                    var selected = PlayniteApi.MainView.SelectedGames?.FirstOrDefault();
                    if (selected != null) RefreshPlayniteUI(selected);
                }
                catch (OperationCanceledException) { }
                catch (Exception ex)
                {
                    logger.Error(ex, "Erro na sincronização automática.");
                }
            }, token);
        }

        private void Games_ItemCollectionChanged(object sender, ItemCollectionChangedEventArgs<Game> e)
        {
            if (e.AddedItems == null || e.AddedItems.Count == 0) return;

            var added = e.AddedItems.Where(g => g.PluginId == SteamPluginId).ToList();
            if (added.Count == 0) return;

            var token = _disposeCts.Token;
            Task.Run(async () =>
            {
                try
                {
                    await Task.Delay(3000, token);
                    if (token.IsCancellationRequested) return;

                    foreach (var game in added)
                    {
                        if (token.IsCancellationRequested) return;

                        try
                        {
                            VerificarEAdicionarTagSteamTools(game);

                            if (((_settingsVM.Settings.AutoSyncPlaytime && _syncService.IsSteamToolsGame(game))
                                || _settingsVM.Settings.SyncAllSteamGamesPlaytime)
                                && _playtimeService.Sync(game) == PlaytimeSyncResult.Synced)
                            {
                                PlayniteApi.Notifications.Add(new NotificationMessage(
                                    Guid.NewGuid().ToString(),
                                    string.Format(ResourceProvider.GetString("LOCLocalAchievementsPlaytimeNotification"), game.Name, Math.Round(game.Playtime / 3600.0, 1)),
                                    NotificationType.Info));
                            }
                        }
                        catch (Exception ex)
                        {
                            logger.Error(ex, $"Erro ao processar jogo novo: {game?.Name}");
                        }
                    }
                }
                catch (OperationCanceledException) { }
            }, token);
        }

        private void RefreshPlayniteUI(Game gameToRefresh)
        {
            if (gameToRefresh == null) return;

            var token = _disposeCts.Token;
            Task.Run(async () =>
            {
                try
                {
                    RunOnUI(() =>
                    {
                        var currentlySelected = PlayniteApi.MainView.SelectedGames?.ToList();
                        if (currentlySelected != null && currentlySelected.Any(g => g.Id == gameToRefresh.Id))
                        {
                            PlayniteApi.MainView.SelectGames(new List<Guid>());
                        }
                    });

                    await Task.Delay(500, token);
                    if (token.IsCancellationRequested) return;

                    RunOnUI(() =>
                    {
                        PlayniteApi.MainView.SelectGames(new List<Guid> { gameToRefresh.Id });
                    });
                }
                catch (OperationCanceledException) { }
            }, token);
        }

        private void RunOnUI(Action action)
        {
            var dispatcher = PlayniteApi?.MainView?.UIDispatcher;
            if (dispatcher == null || dispatcher.CheckAccess())
                action();
            else
                dispatcher.Invoke(action);
        }

        public override ISettings GetSettings(bool firstRunSettings) { return _settingsVM; }
        public override System.Windows.Controls.UserControl GetSettingsView(bool firstRunSettings) { return new LocalAchievementsSettingsView(() => StartUpdateCheck(true), () => SyncAllSteamPlaytimeFromSettings(), () => SyncCustomRunnerFromSettings(), () => PlayniteApi.Dialogs.SelectFolder(), onDone => ManageMillenniumAddon(onDone)) { DataContext = _settingsVM }; }
    }
}
