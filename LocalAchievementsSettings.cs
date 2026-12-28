using Playnite.SDK;
using Playnite.SDK.Data;
using System.Collections.Generic;

namespace LocalAchievements
{
    public class LocalAchievementsSettings : ObservableObject
    {
        private bool enableAutoSyncOnStartup = true;
        private bool selectMissingArtwork = true;
        public bool SelectMissingArtwork { get => selectMissingArtwork; set => SetValue(ref selectMissingArtwork, value); }
        private bool showSteamLaunchAnimation = false;
        public bool ShowSteamLaunchAnimation { get => showSteamLaunchAnimation; set => SetValue(ref showSteamLaunchAnimation, value); }
        private bool autoSyncPlaytime = true;
        private bool syncAllSteamGamesPlaytime = false;
        private bool enableSteamPlaytimeEditor = false;
        private bool enableCustomRunnerTracking = false;
        private string customRunnerExePath = string.Empty;
        private bool enableExtraRunnerExes = false;
        private string customRunnerExePath2 = string.Empty;
        private string customRunnerExePath3 = string.Empty;
        private string customRunnerSavesPath = string.Empty;
        private int customRunnerPlatformMode = 0;
        private bool autoReapplyAchievements = true;
        private int updatePromptMode = 0;
        private string updateFeedUrl = string.Empty;
        private string lastRunVersion = string.Empty;
        private string steamGridDbApiKey = string.Empty;

        public bool EnableAutoSyncOnStartup { get => enableAutoSyncOnStartup; set => SetValue(ref enableAutoSyncOnStartup, value); }
        public bool AutoSyncPlaytime { get => autoSyncPlaytime; set => SetValue(ref autoSyncPlaytime, value); }
        public bool SyncAllSteamGamesPlaytime { get => syncAllSteamGamesPlaytime; set => SetValue(ref syncAllSteamGamesPlaytime, value); }
        public bool EnableSteamPlaytimeEditor { get => enableSteamPlaytimeEditor; set => SetValue(ref enableSteamPlaytimeEditor, value); }
        public bool EnableCustomRunnerTracking { get => enableCustomRunnerTracking; set => SetValue(ref enableCustomRunnerTracking, value); }
        public string CustomRunnerExePath { get => customRunnerExePath; set => SetValue(ref customRunnerExePath, value); }
        public bool EnableExtraRunnerExes { get => enableExtraRunnerExes; set => SetValue(ref enableExtraRunnerExes, value); }
        public string CustomRunnerExePath2 { get => customRunnerExePath2; set => SetValue(ref customRunnerExePath2, value); }
        public string CustomRunnerExePath3 { get => customRunnerExePath3; set => SetValue(ref customRunnerExePath3, value); }
        public string CustomRunnerSavesPath { get => customRunnerSavesPath; set => SetValue(ref customRunnerSavesPath, value); }
        public int CustomRunnerPlatformMode { get => customRunnerPlatformMode; set => SetValue(ref customRunnerPlatformMode, value); }
        public bool AutoReapplyAchievements { get => autoReapplyAchievements; set => SetValue(ref autoReapplyAchievements, value); }
        public int UpdatePromptMode { get => updatePromptMode; set => SetValue(ref updatePromptMode, value); }
        public string UpdateFeedUrl { get => updateFeedUrl; set => SetValue(ref updateFeedUrl, value); }
        public string LastRunVersion { get => lastRunVersion; set => SetValue(ref lastRunVersion, value); }
        public string SteamGridDbApiKey { get => steamGridDbApiKey; set => SetValue(ref steamGridDbApiKey, value); }

        public List<string> GetActiveRunnerExePaths()
        {
            var paths = new List<string>();
            if (!string.IsNullOrWhiteSpace(customRunnerExePath)) paths.Add(customRunnerExePath.Trim());
            if (enableExtraRunnerExes)
            {
                if (!string.IsNullOrWhiteSpace(customRunnerExePath2)) paths.Add(customRunnerExePath2.Trim());
                if (!string.IsNullOrWhiteSpace(customRunnerExePath3)) paths.Add(customRunnerExePath3.Trim());
            }
            return paths;
        }
    }

    public class LocalAchievementsSettingsViewModel : ObservableObject, ISettings
    {
        private readonly LocalAchievements plugin;
        private LocalAchievementsSettings editingClone { get; set; }

        private LocalAchievementsSettings settings;
        public LocalAchievementsSettings Settings { get => settings; set => SetValue(ref settings, value); }

        public LocalAchievementsSettingsViewModel(LocalAchievements plugin)
        {
            this.plugin = plugin;
            var savedSettings = plugin.LoadPluginSettings<LocalAchievementsSettings>();

            if (savedSettings != null)
            {
                Settings = savedSettings;
            }
            else
            {
                Settings = new LocalAchievementsSettings();
            }
        }

        public void BeginEdit()
        {
            editingClone = Serialization.GetClone(Settings);
        }

        public void CancelEdit()
        {
            Settings = editingClone;
        }

        public void EndEdit()
        {
            plugin.SavePluginSettings(Settings);
        }

        public bool VerifySettings(out List<string> errors)
        {
            errors = new List<string>();
            return true;
        }
    }
}
