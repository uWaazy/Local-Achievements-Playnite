using LocalAchievements.Services;
using Microsoft.Win32;
using Playnite.SDK;
using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;

namespace LocalAchievements
{
    public class LocalAchievementsSettingsView : UserControl
    {
        public LocalAchievementsSettingsView(Action checkForUpdates, Action syncAllPlaytime, Action syncCustomRunner, Func<string> selectFolder, Action<Action> manageAddon)
        {
            var title = new TextBlock
            {
                Text = "Local Achievements",
                FontSize = 18,
                FontWeight = FontWeights.Bold
            };

            var subtitle = new TextBlock
            {
                Margin = new Thickness(0, 2, 0, 16),
                Opacity = 0.7
            };
            subtitle.SetResourceReference(TextBlock.TextProperty, "LOCLocalAchievementsSettingsSubtitle");

            var autoStartup = new CheckBox();
            autoStartup.SetResourceReference(ContentControl.ContentProperty, "LOCLocalAchievementsSettingsAutoStartup");
            autoStartup.SetBinding(CheckBox.IsCheckedProperty, new Binding("Settings.EnableAutoSyncOnStartup"));

            var autoPlaytime = new CheckBox { Margin = new Thickness(0, 10, 0, 0) };
            autoPlaytime.SetResourceReference(ContentControl.ContentProperty, "LOCLocalAchievementsSettingsAutoPlaytime");
            autoPlaytime.SetBinding(CheckBox.IsCheckedProperty, new Binding("Settings.AutoSyncPlaytime"));

            var autoReapply = new CheckBox { Margin = new Thickness(0, 16, 0, 0) };
            autoReapply.SetResourceReference(ContentControl.ContentProperty, "LOCLocalAchievementsSettingsAutoReapply");
            autoReapply.SetBinding(CheckBox.IsCheckedProperty, new Binding("Settings.AutoReapplyAchievements"));

            var runnerHeader = new TextBlock
            {
                Margin = new Thickness(0, 24, 0, 6),
                FontWeight = FontWeights.Bold
            };
            runnerHeader.SetResourceReference(TextBlock.TextProperty, "LOCLocalAchievementsSettingsRunnerHeader");

            var runnerEnable = new CheckBox { Margin = new Thickness(0, 4, 0, 0) };
            runnerEnable.SetResourceReference(ContentControl.ContentProperty, "LOCLocalAchievementsSettingsRunnerEnable");
            runnerEnable.SetBinding(CheckBox.IsCheckedProperty, new Binding("Settings.EnableCustomRunnerTracking"));

            var runnerHint = new TextBlock
            {
                Margin = new Thickness(0, 6, 0, 0),
                Opacity = 0.7,
                TextWrapping = TextWrapping.Wrap
            };
            runnerHint.SetResourceReference(TextBlock.TextProperty, "LOCLocalAchievementsSettingsRunnerHint");

            var runnerExeLabel = new TextBlock { Margin = new Thickness(0, 10, 0, 4) };
            runnerExeLabel.SetResourceReference(TextBlock.TextProperty, "LOCLocalAchievementsSettingsRunnerExeLabel");
            var runnerExeRow = BuildExeRow("Settings.CustomRunnerExePath");

            var extraExesCheck = new CheckBox { Margin = new Thickness(0, 4, 0, 6) };
            extraExesCheck.SetResourceReference(ContentControl.ContentProperty, "LOCLocalAchievementsSettingsRunnerExtraExes");
            extraExesCheck.SetBinding(CheckBox.IsCheckedProperty, new Binding("Settings.EnableExtraRunnerExes"));

            var runnerExeLabel2 = new TextBlock { Margin = new Thickness(0, 4, 0, 4) };
            runnerExeLabel2.SetResourceReference(TextBlock.TextProperty, "LOCLocalAchievementsSettingsRunnerExe2Label");
            var runnerExeRow2 = BuildExeRow("Settings.CustomRunnerExePath2");

            var runnerExeLabel3 = new TextBlock { Margin = new Thickness(0, 4, 0, 4) };
            runnerExeLabel3.SetResourceReference(TextBlock.TextProperty, "LOCLocalAchievementsSettingsRunnerExe3Label");
            var runnerExeRow3 = BuildExeRow("Settings.CustomRunnerExePath3");

            var extraExesPanel = new StackPanel { Margin = new Thickness(16, 0, 0, 4) };
            extraExesPanel.SetBinding(UIElement.IsEnabledProperty, new Binding("Settings.EnableExtraRunnerExes"));
            extraExesPanel.Children.Add(runnerExeLabel2);
            extraExesPanel.Children.Add(runnerExeRow2);
            extraExesPanel.Children.Add(runnerExeLabel3);
            extraExesPanel.Children.Add(runnerExeRow3);

            var runnerSavesLabel = new TextBlock { Margin = new Thickness(0, 6, 0, 4) };
            runnerSavesLabel.SetResourceReference(TextBlock.TextProperty, "LOCLocalAchievementsSettingsRunnerSavesLabel");
            var runnerSavesRow = BuildFolderRow("Settings.CustomRunnerSavesPath", selectFolder);

            var runnerSavesHint = new TextBlock
            {
                Margin = new Thickness(0, 0, 0, 8),
                Opacity = 0.7,
                TextWrapping = TextWrapping.Wrap
            };
            runnerSavesHint.SetResourceReference(TextBlock.TextProperty, "LOCLocalAchievementsSettingsRunnerSavesHint");

            var runnerPlatformLabel = new TextBlock { Margin = new Thickness(0, 4, 0, 4) };
            runnerPlatformLabel.SetResourceReference(TextBlock.TextProperty, "LOCLocalAchievementsSettingsRunnerPlatform");

            var runnerPlatform = new ComboBox
            {
                HorizontalAlignment = HorizontalAlignment.Left,
                MinWidth = 240
            };
            runnerPlatform.Items.Add(ResourceProvider.GetString("LOCLocalAchievementsSettingsRunnerPlatformAuto"));
            runnerPlatform.Items.Add("Xbox Series");
            runnerPlatform.Items.Add("PS5");
            runnerPlatform.SetBinding(Selector.SelectedIndexProperty, new Binding("Settings.CustomRunnerPlatformMode") { Mode = BindingMode.TwoWay });

            var runnerSyncBtn = new Button
            {
                Margin = new Thickness(0, 10, 0, 0),
                Padding = new Thickness(14, 5, 14, 5),
                HorizontalAlignment = HorizontalAlignment.Left
            };
            runnerSyncBtn.SetResourceReference(ContentControl.ContentProperty, "LOCLocalAchievementsRunnerSyncNow");
            runnerSyncBtn.Click += (sender, e) => syncCustomRunner();

            var runnerControlsPanel = new StackPanel();
            runnerControlsPanel.SetBinding(UIElement.IsEnabledProperty, new Binding("Settings.EnableCustomRunnerTracking"));
            runnerControlsPanel.Children.Add(runnerExeLabel);
            runnerControlsPanel.Children.Add(runnerExeRow);
            runnerControlsPanel.Children.Add(extraExesCheck);
            runnerControlsPanel.Children.Add(extraExesPanel);
            runnerControlsPanel.Children.Add(runnerSavesLabel);
            runnerControlsPanel.Children.Add(runnerSavesRow);
            runnerControlsPanel.Children.Add(runnerSavesHint);
            runnerControlsPanel.Children.Add(runnerPlatformLabel);
            runnerControlsPanel.Children.Add(runnerPlatform);
            runnerControlsPanel.Children.Add(runnerSyncBtn);

            var hint = new TextBlock
            {
                Margin = new Thickness(0, 6, 0, 0),
                Opacity = 0.7,
                TextWrapping = TextWrapping.Wrap
            };
            hint.SetResourceReference(TextBlock.TextProperty, "LOCLocalAchievementsSettingsAutoPlaytimeHint");

            var syncAllPlaytimeCheck = new CheckBox { Margin = new Thickness(0, 14, 0, 0) };
            syncAllPlaytimeCheck.SetResourceReference(ContentControl.ContentProperty, "LOCLocalAchievementsSettingsSyncAllPlaytime");
            syncAllPlaytimeCheck.SetBinding(CheckBox.IsCheckedProperty, new Binding("Settings.SyncAllSteamGamesPlaytime"));

            var syncAllPlaytimeHint = new TextBlock
            {
                Margin = new Thickness(0, 6, 0, 0),
                Opacity = 0.7,
                TextWrapping = TextWrapping.Wrap
            };
            syncAllPlaytimeHint.SetResourceReference(TextBlock.TextProperty, "LOCLocalAchievementsSettingsSyncAllPlaytimeHint");

            var syncAllPlaytimeBtn = new Button
            {
                Margin = new Thickness(0, 8, 0, 0),
                Padding = new Thickness(14, 5, 14, 5),
                HorizontalAlignment = HorizontalAlignment.Left
            };
            syncAllPlaytimeBtn.SetResourceReference(ContentControl.ContentProperty, "LOCLocalAchievementsSettingsSyncAllPlaytimeNow");
            syncAllPlaytimeBtn.SetBinding(UIElement.IsEnabledProperty, new Binding("Settings.SyncAllSteamGamesPlaytime"));
            syncAllPlaytimeBtn.Click += (sender, e) => syncAllPlaytime();

            var steamPlaytimeEditor = new CheckBox { Margin = new Thickness(0, 14, 0, 0) };
            steamPlaytimeEditor.SetResourceReference(ContentControl.ContentProperty, "LOCLocalAchievementsSettingsSteamPlaytimeEditor");
            steamPlaytimeEditor.SetBinding(CheckBox.IsCheckedProperty, new Binding("Settings.EnableSteamPlaytimeEditor"));

            var steamPlaytimeEditorHint = new TextBlock
            {
                Margin = new Thickness(0, 6, 0, 0),
                Opacity = 0.7,
                TextWrapping = TextWrapping.Wrap
            };
            steamPlaytimeEditorHint.SetResourceReference(TextBlock.TextProperty, "LOCLocalAchievementsSettingsSteamPlaytimeEditorHint");

            var openLog = new Button
            {
                Margin = new Thickness(0, 20, 0, 0),
                Padding = new Thickness(14, 5, 14, 5),
                HorizontalAlignment = HorizontalAlignment.Left
            };
            openLog.SetResourceReference(ContentControl.ContentProperty, "LOCLocalAchievementsSettingsOpenLog");
            openLog.Click += (sender, e) => AdvancedLogger.OpenLogLocation();

            var updateLabel = new TextBlock
            {
                Margin = new Thickness(0, 24, 0, 6),
                FontWeight = FontWeights.Bold
            };
            updateLabel.SetResourceReference(TextBlock.TextProperty, "LOCLocalAchievementsSettingsUpdateMode");

            var updateMode = new ComboBox
            {
                HorizontalAlignment = HorizontalAlignment.Left,
                MinWidth = 320
            };
            updateMode.Items.Add(ResourceProvider.GetString("LOCLocalAchievementsSettingsUpdateModeDialog"));
            updateMode.Items.Add(ResourceProvider.GetString("LOCLocalAchievementsSettingsUpdateModeNotification"));
            updateMode.Items.Add(ResourceProvider.GetString("LOCLocalAchievementsSettingsUpdateModeOff"));
            updateMode.SetBinding(Selector.SelectedIndexProperty, new Binding("Settings.UpdatePromptMode") { Mode = BindingMode.TwoWay });

            var checkUpdates = new Button
            {
                Margin = new Thickness(0, 10, 0, 0),
                Padding = new Thickness(14, 5, 14, 5),
                HorizontalAlignment = HorizontalAlignment.Left
            };
            checkUpdates.SetResourceReference(ContentControl.ContentProperty, "LOCLocalAchievementsSettingsCheckUpdates");
            checkUpdates.Click += (sender, e) => checkForUpdates();

            var panel = new StackPanel { Margin = new Thickness(20) };
            panel.Children.Add(title);
            panel.Children.Add(subtitle);
            panel.Children.Add(autoStartup);
            panel.Children.Add(autoPlaytime);
            panel.Children.Add(hint);
            panel.Children.Add(syncAllPlaytimeCheck);
            panel.Children.Add(syncAllPlaytimeHint);
            panel.Children.Add(syncAllPlaytimeBtn);
            panel.Children.Add(steamPlaytimeEditor);
            panel.Children.Add(steamPlaytimeEditorHint);
            panel.Children.Add(autoReapply);
            panel.Children.Add(new TextBlock
            {
                Text = Services.NonSteam.Messages.T("Title"),
                FontWeight = FontWeights.Bold, Margin = new Thickness(0, 20, 0, 6)
            });
            var art = new CheckBox { Content = Services.NonSteam.Messages.T("SelectArt") };
            art.SetBinding(CheckBox.IsCheckedProperty, new Binding("Settings.SelectMissingArtwork"));
            panel.Children.Add(art);
            var steamSplash = new CheckBox { Margin = new Thickness(0, 8, 0, 0) };
            steamSplash.SetResourceReference(ContentControl.ContentProperty, "LOCLocalAchievementsNSShowLaunchSplash");
            steamSplash.SetBinding(CheckBox.IsCheckedProperty, new Binding("Settings.ShowSteamLaunchAnimation"));
            panel.Children.Add(steamSplash);
            var addon = new Button { Content = Services.NonSteam.MillenniumAddon.GetActionLabel(), Margin = new Thickness(0, 8, 0, 4), Padding = new Thickness(14, 5, 14, 5), HorizontalAlignment = HorizontalAlignment.Left };
            addon.Click += (s, e) => manageAddon(() => addon.Dispatcher.Invoke(() => addon.Content = Services.NonSteam.MillenniumAddon.GetActionLabel()));
            panel.Children.Add(addon);
            panel.Children.Add(new TextBlock
            {
                Text = Services.NonSteam.Messages.T("AddonHint"),
                Margin = new Thickness(0, 2, 0, 4),
                Opacity = 0.7,
                TextWrapping = TextWrapping.Wrap
            });
            panel.Children.Add(runnerHeader);
            panel.Children.Add(runnerEnable);
            panel.Children.Add(runnerHint);
            panel.Children.Add(runnerControlsPanel);
            panel.Children.Add(openLog);
            panel.Children.Add(updateLabel);
            panel.Children.Add(updateMode);
            panel.Children.Add(checkUpdates);

            Content = new ScrollViewer
            {
                Content = panel,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto
            };
        }

        private static StackPanel BuildExeRow(string bindingPath)
        {
            var exeBox = new TextBox
            {
                MinWidth = 340,
                Padding = new Thickness(6, 4, 6, 4),
                Margin = new Thickness(0, 0, 8, 0)
            };
            exeBox.SetBinding(TextBox.TextProperty, new Binding(bindingPath)
            {
                Mode = BindingMode.TwoWay,
                UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged
            });

            var browseBtn = new Button
            {
                Padding = new Thickness(12, 4, 12, 4)
            };
            browseBtn.SetResourceReference(ContentControl.ContentProperty, "LOCLocalAchievementsSettingsRunnerBrowse");
            browseBtn.Click += (sender, e) =>
            {
                var dlg = new OpenFileDialog
                {
                    Filter = "Executable (*.exe)|*.exe|All files (*.*)|*.*",
                    CheckFileExists = true
                };
                if (dlg.ShowDialog() == true)
                {
                    exeBox.Text = dlg.FileName;
                }
            };

            var row = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Margin = new Thickness(0, 0, 0, 8)
            };
            row.Children.Add(exeBox);
            row.Children.Add(browseBtn);
            return row;
        }

        private static StackPanel BuildFolderRow(string bindingPath, Func<string> selectFolder)
        {
            var folderBox = new TextBox
            {
                MinWidth = 340,
                Padding = new Thickness(6, 4, 6, 4),
                Margin = new Thickness(0, 0, 8, 0)
            };
            folderBox.SetBinding(TextBox.TextProperty, new Binding(bindingPath)
            {
                Mode = BindingMode.TwoWay,
                UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged
            });

            var browseBtn = new Button
            {
                Padding = new Thickness(12, 4, 12, 4)
            };
            browseBtn.SetResourceReference(ContentControl.ContentProperty, "LOCLocalAchievementsSettingsRunnerBrowse");
            browseBtn.Click += (sender, e) =>
            {
                string picked = selectFolder?.Invoke();
                if (!string.IsNullOrWhiteSpace(picked))
                    folderBox.Text = picked;
            };

            var row = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Margin = new Thickness(0, 0, 0, 4)
            };
            row.Children.Add(folderBox);
            row.Children.Add(browseBtn);
            return row;
        }
    }
}
