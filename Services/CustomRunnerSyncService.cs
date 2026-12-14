using Newtonsoft.Json;
using Playnite.SDK;
using Playnite.SDK.Models;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace LocalAchievements.Services
{
    public enum CustomRunnerPlatformMode
    {
        Auto = 0,
        XboxSeries = 1,
        PS5 = 2
    }

    public class PersistedAchievementUnlock
    {
        public string Name { get; set; }
        public string ApiName { get; set; }
        public DateTime DateUnlocked { get; set; }
        public string Source { get; set; }
    }

    public class CustomRunnerGameState
    {
        public Dictionary<string, PersistedAchievementUnlock> Unlocked { get; set; } = new Dictionary<string, PersistedAchievementUnlock>(StringComparer.OrdinalIgnoreCase);
    }

    public class CustomRunnerStateStore
    {
        public Dictionary<string, CustomRunnerGameState> Games { get; set; } = new Dictionary<string, CustomRunnerGameState>(StringComparer.OrdinalIgnoreCase);
    }

    public class CustomRunnerSyncReport
    {
        public int NewlyUnlocked { get; set; }
        public int RestoredFromState { get; set; }
        public int TotalUnlocked { get; set; }
        public int TotalAchievements { get; set; }
        public string DetectedPlatform { get; set; }
        public string Error { get; set; }
        public Dictionary<string, Rage9ProgressInfo> Progress { get; set; } = new Dictionary<string, Rage9ProgressInfo>(StringComparer.OrdinalIgnoreCase);
    }

    public class CustomRunnerSyncService
    {
        private const string SSGuid = "cebe6d32-8c46-4459-b993-5a5189d60788";
        private readonly IPlayniteAPI _api;
        private readonly string _stateFilePath;
        private readonly object _stateLock = new object();
        private readonly object _syncLock = new object();
        private CustomRunnerStateStore _cachedStore;

        public string PluginUserDataPath { get; }

        public CustomRunnerSyncService(IPlayniteAPI api, string pluginUserDataPath)
        {
            _api = api;
            PluginUserDataPath = pluginUserDataPath;
            _stateFilePath = Path.Combine(pluginUserDataPath, "local-achievements-state.json");
        }

        public string GetSuccessStoryJsonPath(Guid gameId)
        {
            return Path.Combine(_api.Paths.ExtensionsDataPath, SSGuid, "SuccessStory", $"{gameId}.json");
        }

        public static string NormalizeTitle(string title)
        {
            if (string.IsNullOrWhiteSpace(title)) return string.Empty;

            string decomposed = title.Normalize(NormalizationForm.FormD);
            var sb = new StringBuilder(decomposed.Length);
            bool lastWasSpace = false;

            for (int i = 0; i < decomposed.Length; i++)
            {
                char c = decomposed[i];
                var cat = CharUnicodeInfo.GetUnicodeCategory(c);
                if (cat == UnicodeCategory.NonSpacingMark) continue;

                if (char.IsLetterOrDigit(c))
                {
                    sb.Append(char.ToLowerInvariant(c));
                    lastWasSpace = false;
                }
                else if (char.IsWhiteSpace(c))
                {
                    if (!lastWasSpace && sb.Length > 0)
                    {
                        sb.Append(' ');
                        lastWasSpace = true;
                    }
                }
            }

            return sb.ToString().Trim();
        }

        public static string DetectPlatform(List<SuccessStoryAchievement> items, CustomRunnerPlatformMode mode)
        {
            if (mode == CustomRunnerPlatformMode.XboxSeries) return "Xbox Series";
            if (mode == CustomRunnerPlatformMode.PS5) return "PS5";

            if (items != null && items.Any(a => a.GamerScore.HasValue && a.GamerScore.Value > 0))
                return "Xbox Series";

            return "PS5";
        }

        public bool HasSavedState(Guid gameId)
        {
            lock (_stateLock)
            {
                var store = LoadStoreUnsafe();
                return store.Games.TryGetValue(gameId.ToString(), out var gameState)
                    && gameState?.Unlocked != null
                    && gameState.Unlocked.Count > 0;
            }
        }

        public bool MatchesConfiguredRunner(Game game, IEnumerable<string> configuredExePaths)
        {
            if (game == null || configuredExePaths == null) return false;

            foreach (string configuredExePath in configuredExePaths)
            {
                if (MatchesSingleRunner(game, configuredExePath))
                    return true;
            }

            return false;
        }

        private static string SafeGetFileName(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) return null;
            try
            {
                string cleaned = path.Trim().Trim('"');
                if (cleaned.IndexOfAny(Path.GetInvalidPathChars()) >= 0) return null;
                return Path.GetFileName(cleaned);
            }
            catch
            {
                return null;
            }
        }

        private static string SafeGetDirectoryName(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) return null;
            try
            {
                string cleaned = path.Trim().Trim('"');
                if (cleaned.IndexOfAny(Path.GetInvalidPathChars()) >= 0) return null;
                return Path.GetDirectoryName(cleaned);
            }
            catch
            {
                return null;
            }
        }

        private static string SafeGetFullPath(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) return null;
            try
            {
                string cleaned = path.Trim().Trim('"');
                if (cleaned.IndexOfAny(Path.GetInvalidPathChars()) >= 0) return null;
                return Path.GetFullPath(cleaned);
            }
            catch
            {
                return null;
            }
        }

        private bool MatchesSingleRunner(Game game, string configuredExePath)
        {
            if (game == null || string.IsNullOrWhiteSpace(configuredExePath)) return false;

            string targetFull = SafeGetFullPath(configuredExePath);
            string targetName = SafeGetFileName(configuredExePath);
            string runnerDir = SafeGetDirectoryName(configuredExePath);
            string targetDir = SafeGetFullPath(runnerDir);
            if (string.IsNullOrEmpty(targetName)) return false;

            if (game.GameActions != null)
            {
                foreach (var action in game.GameActions)
                {
                    if (action == null) continue;

                    if (!string.IsNullOrWhiteSpace(action.Path))
                    {
                        string rawPath = action.Path;
                        try { rawPath = _api.ExpandGameVariables(game, rawPath); } catch { }

                        string actionFull = SafeGetFullPath(rawPath);
                        if (!string.IsNullOrEmpty(targetFull) && !string.IsNullOrEmpty(actionFull)
                            && string.Equals(actionFull, targetFull, StringComparison.OrdinalIgnoreCase))
                        {
                            return true;
                        }

                        string actionFile = SafeGetFileName(rawPath);
                        if (!string.IsNullOrEmpty(actionFile)
                            && string.Equals(actionFile, targetName, StringComparison.OrdinalIgnoreCase))
                        {
                            return true;
                        }

                        if (!string.IsNullOrEmpty(game.InstallDirectory) && !string.IsNullOrEmpty(targetFull))
                        {
                            try
                            {
                                string cleaned = rawPath.Trim().Trim('"');
                                if (cleaned.IndexOfAny(Path.GetInvalidPathChars()) < 0 && !Path.IsPathRooted(cleaned))
                                {
                                    string combined = SafeGetFullPath(Path.Combine(game.InstallDirectory.Trim().Trim('"'), cleaned));
                                    if (!string.IsNullOrEmpty(combined)
                                        && string.Equals(combined, targetFull, StringComparison.OrdinalIgnoreCase))
                                    {
                                        return true;
                                    }
                                }
                            }
                            catch { }
                        }
                    }

                    if (!string.IsNullOrWhiteSpace(action.WorkingDir) && !string.IsNullOrEmpty(targetDir))
                    {
                        string rawWorkDir = action.WorkingDir;
                        try { rawWorkDir = _api.ExpandGameVariables(game, rawWorkDir); } catch { }
                        string workFull = SafeGetFullPath(rawWorkDir);
                        if (!string.IsNullOrEmpty(workFull)
                            && string.Equals(
                                workFull.TrimEnd(Path.DirectorySeparatorChar),
                                targetDir.TrimEnd(Path.DirectorySeparatorChar),
                                StringComparison.OrdinalIgnoreCase))
                        {
                            return true;
                        }
                    }

                    if (!string.IsNullOrWhiteSpace(action.Arguments))
                    {
                        string rawArgs = action.Arguments;
                        try { rawArgs = _api.ExpandGameVariables(game, rawArgs); } catch { }
                        if ((!string.IsNullOrEmpty(targetFull) && rawArgs.IndexOf(targetFull, StringComparison.OrdinalIgnoreCase) >= 0)
                            || rawArgs.IndexOf(targetName, StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            return true;
                        }
                    }

                    if (!string.IsNullOrWhiteSpace(action.Script))
                    {
                        if ((!string.IsNullOrEmpty(targetFull) && action.Script.IndexOf(targetFull, StringComparison.OrdinalIgnoreCase) >= 0)
                            || action.Script.IndexOf(targetName, StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            return true;
                        }
                    }
                }
            }

            if (!string.IsNullOrWhiteSpace(game.InstallDirectory) && !string.IsNullOrEmpty(targetDir))
            {
                string gameDir = SafeGetFullPath(game.InstallDirectory);
                if (!string.IsNullOrEmpty(gameDir)
                    && string.Equals(
                        gameDir.TrimEnd(Path.DirectorySeparatorChar),
                        targetDir.TrimEnd(Path.DirectorySeparatorChar),
                        StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            return false;
        }

        public SuccessStoryDatabase LoadSuccessStoryDatabase(Guid gameId, out string error)
        {
            error = null;
            string jsonPath = GetSuccessStoryJsonPath(gameId);
            if (!File.Exists(jsonPath))
            {
                error = $"SuccessStory has no data file for this game ({gameId}.json).";
                return null;
            }

            try
            {
                string content;
                using (var fs = new FileStream(jsonPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                using (var sr = new StreamReader(fs, Encoding.UTF8))
                    content = sr.ReadToEnd();

                var db = JsonConvert.DeserializeObject<SuccessStoryDatabase>(content);
                if (db == null || db.Items == null)
                {
                    error = "The SuccessStory data file could not be read or has no achievements.";
                    return null;
                }

                return db;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return null;
            }
        }

        public CustomRunnerSyncReport SyncGame(Game game, IEnumerable<string> runnerExePaths, CustomRunnerPlatformMode platformMode, string customSavesPath = null)
        {
            lock (_syncLock)
            {
                return SyncGameCore(game, runnerExePaths, platformMode, customSavesPath);
            }
        }

        private CustomRunnerSyncReport SyncGameCore(Game game, IEnumerable<string> runnerExePaths, CustomRunnerPlatformMode platformMode, string customSavesPath)
        {
            var report = new CustomRunnerSyncReport();
            if (game == null)
            {
                report.Error = "No game selected.";
                return report;
            }

            var db = LoadSuccessStoryDatabase(game.Id, out string loadError);
            if (db == null)
            {
                report.Error = loadError;
                return report;
            }

            report.TotalAchievements = db.Items.Count;
            report.DetectedPlatform = DetectPlatform(db.Items, platformMode);

            var eval = Rage9StatsService.Evaluate(runnerExePaths, Path.GetDirectoryName(_stateFilePath), customSavesPath);
            report.Progress = eval.ProgressByNormalizedTitle;

            bool jsonChanged = false;
            bool stateChanged = false;

            lock (_stateLock)
            {
                var store = LoadStoreUnsafe();
                string gameKey = game.Id.ToString();
                if (!store.Games.TryGetValue(gameKey, out var gameState) || gameState == null)
                {
                    gameState = new CustomRunnerGameState();
                    store.Games[gameKey] = gameState;
                }
                if (gameState.Unlocked == null)
                    gameState.Unlocked = new Dictionary<string, PersistedAchievementUnlock>(StringComparer.OrdinalIgnoreCase);

                foreach (var ach in db.Items)
                {
                    if (!IsUnlocked(ach)) continue;

                    string norm = NormalizeTitle(ach.Name);
                    if (string.IsNullOrEmpty(norm)) continue;

                    if (!gameState.Unlocked.ContainsKey(norm))
                    {
                        gameState.Unlocked[norm] = new PersistedAchievementUnlock
                        {
                            Name = ach.Name,
                            ApiName = ach.ApiName,
                            DateUnlocked = ach.DateUnlocked.Value,
                            Source = "successstory"
                        };
                        stateChanged = true;
                    }
                }

                foreach (var ach in db.Items)
                {
                    if (IsUnlocked(ach)) continue;

                    string norm = NormalizeTitle(ach.Name);
                    if (!string.IsNullOrEmpty(norm) && gameState.Unlocked.TryGetValue(norm, out var saved) && saved.DateUnlocked.Year > 2000)
                    {
                        ach.DateUnlocked = saved.DateUnlocked;
                        jsonChanged = true;
                        report.RestoredFromState++;
                    }
                }

                foreach (var proof in eval.Proofs)
                {
                    var target = FindAchievement(db.Items, proof.Name, proof.ApiName);
                    if (target == null) continue;

                    string norm = NormalizeTitle(target.Name);
                    if (!IsUnlocked(target))
                    {
                        target.DateUnlocked = proof.DateUnlocked;
                        jsonChanged = true;
                        report.NewlyUnlocked++;
                    }

                    if (!string.IsNullOrEmpty(norm) && !gameState.Unlocked.ContainsKey(norm))
                    {
                        gameState.Unlocked[norm] = new PersistedAchievementUnlock
                        {
                            Name = target.Name,
                            ApiName = target.ApiName,
                            DateUnlocked = target.DateUnlocked.Value,
                            Source = proof.Source
                        };
                        stateChanged = true;
                    }
                }

                var platinum = FindAchievement(db.Items, Rage9StatsService.PlatinumAchievementName, null);
                if (platinum != null && !IsUnlocked(platinum) && db.Items.Count == Rage9StatsService.ExpectedTotalAchievements)
                {
                    int otherUnlocked = db.Items.Count(a => !ReferenceEquals(a, platinum) && IsUnlocked(a));
                    if (otherUnlocked >= Rage9StatsService.RequiredForPlatinum)
                    {
                        DateTime latestDate = db.Items
                            .Where(a => !ReferenceEquals(a, platinum) && IsUnlocked(a))
                            .Max(a => a.DateUnlocked.Value);

                        platinum.DateUnlocked = latestDate;
                        jsonChanged = true;
                        report.NewlyUnlocked++;

                        string normPlat = NormalizeTitle(platinum.Name);
                        if (!string.IsNullOrEmpty(normPlat) && !gameState.Unlocked.ContainsKey(normPlat))
                        {
                            gameState.Unlocked[normPlat] = new PersistedAchievementUnlock
                            {
                                Name = platinum.Name,
                                ApiName = platinum.ApiName,
                                DateUnlocked = latestDate,
                                Source = "platinum-54-of-54"
                            };
                            stateChanged = true;
                        }
                    }
                    else if (otherUnlocked > 0)
                    {
                        if (SuccessStorySyncService.ApplyProgressionIfChanged(platinum, 0.0, Rage9StatsService.RequiredForPlatinum, otherUnlocked))
                            jsonChanged = true;
                    }
                }

                foreach (var ach in db.Items)
                {
                    if (IsUnlocked(ach)) continue;

                    string norm = NormalizeTitle(ach.Name);
                    if (!string.IsNullOrEmpty(norm) && eval.ProgressByNormalizedTitle.TryGetValue(norm, out var prog)
                        && prog.Max > prog.Min && prog.Value > prog.Min)
                    {
                        bool isFloat = Math.Abs(prog.Max - Math.Truncate(prog.Max)) > 0.001;
                        double clamped = SuccessStorySyncService.ClampLockedProgress(prog.Value, prog.Min, prog.Max, isFloat);
                        if (clamped > prog.Min && SuccessStorySyncService.ApplyProgressionIfChanged(ach, prog.Min, prog.Max, clamped))
                            jsonChanged = true;
                    }
                }

                if (stateChanged)
                    SaveStoreUnsafe(store);
            }

            if (jsonChanged)
            {
                WriteSuccessStoryDatabase(game.Id, db);
                AdvancedLogger.Log($"[RAGE9] {game.Name} ({report.DetectedPlatform}): +{report.NewlyUnlocked} new, {report.RestoredFromState} restored from local state.");
            }

            report.TotalUnlocked = db.Items.Count(IsUnlocked);
            return report;
        }

        private void WriteSuccessStoryDatabase(Guid gameId, SuccessStoryDatabase db)
        {
            string jsonPath = GetSuccessStoryJsonPath(gameId);
            var attributes = File.GetAttributes(jsonPath);
            if ((attributes & FileAttributes.ReadOnly) == FileAttributes.ReadOnly)
                File.SetAttributes(jsonPath, attributes & ~FileAttributes.ReadOnly);

            SuccessStorySyncService.BeginOwnWrite(jsonPath);
            try
            {
                File.WriteAllText(jsonPath, JsonConvert.SerializeObject(db, Formatting.Indented), new UTF8Encoding(false));
            }
            finally
            {
                SuccessStorySyncService.EndOwnWrite(jsonPath);
            }
        }

        private static bool IsUnlocked(SuccessStoryAchievement ach)
        {
            return ach != null && ach.DateUnlocked.HasValue && ach.DateUnlocked.Value.Year > 2000;
        }

        private static SuccessStoryAchievement FindAchievement(List<SuccessStoryAchievement> items, string name, string apiName)
        {
            if (items == null) return null;

            if (!string.IsNullOrWhiteSpace(apiName))
            {
                var byApi = items.FirstOrDefault(a => !string.IsNullOrWhiteSpace(a.ApiName)
                    && string.Equals(a.ApiName.Trim(), apiName.Trim(), StringComparison.OrdinalIgnoreCase));
                if (byApi != null) return byApi;
            }

            string targetNorm = NormalizeTitle(name);
            if (string.IsNullOrEmpty(targetNorm)) return null;

            return items.FirstOrDefault(a => string.Equals(NormalizeTitle(a.Name), targetNorm, StringComparison.OrdinalIgnoreCase));
        }

        private CustomRunnerStateStore LoadStoreUnsafe()
        {
            if (_cachedStore != null) return _cachedStore;

            try
            {
                if (File.Exists(_stateFilePath))
                {
                    string json = File.ReadAllText(_stateFilePath, Encoding.UTF8);
                    _cachedStore = JsonConvert.DeserializeObject<CustomRunnerStateStore>(json);
                }
            }
            catch (Exception ex)
            {
                AdvancedLogger.Log($"[RAGE9] Failed to load local state file: {ex.Message}");
            }

            if (_cachedStore == null) _cachedStore = new CustomRunnerStateStore();
            if (_cachedStore.Games == null) _cachedStore.Games = new Dictionary<string, CustomRunnerGameState>(StringComparer.OrdinalIgnoreCase);

            return _cachedStore;
        }

        private void SaveStoreUnsafe(CustomRunnerStateStore store)
        {
            try
            {
                string dir = Path.GetDirectoryName(_stateFilePath);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

                string tempFile = _stateFilePath + ".tmp";
                File.WriteAllText(tempFile, JsonConvert.SerializeObject(store, Formatting.Indented), new UTF8Encoding(false));
                if (File.Exists(_stateFilePath))
                    File.Delete(_stateFilePath);
                File.Move(tempFile, _stateFilePath);
            }
            catch (Exception ex)
            {
                AdvancedLogger.Log($"[RAGE9] Failed to save local state file: {ex.Message}");
            }
        }
    }
}
