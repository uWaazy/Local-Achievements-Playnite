using LocalAchievements.Services;
using Playnite.SDK;
using Playnite.SDK.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace LocalAchievements.Views
{
    public class CustomRunnerAchievementsViewer
    {
        private enum FilterMode
        {
            All,
            Unlocked,
            Locked
        }

        private readonly IPlayniteAPI _api;
        private readonly CustomRunnerSyncService _syncService;
        private readonly Game _game;
        private readonly IReadOnlyList<string> _runnerExePaths;
        private readonly string _customSavesPath;
        private readonly CustomRunnerPlatformMode _platformMode;
        private readonly Action _onChanged;

        private Window _window;
        private TextBlock _platformBadgeText;
        private TextBlock _counterText;
        private TextBlock _percentText;
        private ProgressBar _progressBar;
        private StackPanel _listPanel;
        private Button _filterAllBtn;
        private Button _filterUnlockedBtn;
        private Button _filterLockedBtn;
        private Button _revealHiddenBtn;

        private FilterMode _filter = FilterMode.All;
        private bool _revealHidden;
        private List<SuccessStoryAchievement> _items = new List<SuccessStoryAchievement>();
        private Dictionary<string, Rage9ProgressInfo> _progressMap = new Dictionary<string, Rage9ProgressInfo>(StringComparer.OrdinalIgnoreCase);

        public CustomRunnerAchievementsViewer(
            IPlayniteAPI api,
            CustomRunnerSyncService syncService,
            Game game,
            IReadOnlyList<string> runnerExePaths,
            string customSavesPath,
            CustomRunnerPlatformMode platformMode,
            Action onChanged)
        {
            _api = api;
            _syncService = syncService;
            _game = game;
            _runnerExePaths = runnerExePaths;
            _customSavesPath = customSavesPath;
            _platformMode = platformMode;
            _onChanged = onChanged;
        }

        public void ShowDialog()
        {
            _window = _api.Dialogs.CreateWindow(new WindowCreationOptions
            {
                ShowMinimizeButton = false,
                ShowMaximizeButton = true
            });

            _window.Title = string.Format(ResourceProvider.GetString("LOCLocalAchievementsRunnerViewerTitle"), _game.Name);
            _window.Width = 760;
            _window.Height = 640;
            _window.MinWidth = 560;
            _window.MinHeight = 420;
            _window.WindowStartupLocation = WindowStartupLocation.CenterOwner;
            _window.Owner = _api.Dialogs.GetCurrentAppWindow();

            var root = new DockPanel { Margin = new Thickness(16) };

            var headerPanel = BuildHeader();
            DockPanel.SetDock(headerPanel, Dock.Top);
            root.Children.Add(headerPanel);

            var toolbar = BuildToolbar();
            DockPanel.SetDock(toolbar, Dock.Top);
            root.Children.Add(toolbar);

            _listPanel = new StackPanel { Margin = new Thickness(0, 6, 6, 6) };
            var scroll = new ScrollViewer
            {
                Content = _listPanel,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto
            };
            root.Children.Add(scroll);

            _window.Content = root;
            _window.Loaded += (s, e) => ReloadDataAsync(false);
            _window.ShowDialog();
        }

        private UIElement BuildHeader()
        {
            var stack = new StackPanel { Margin = new Thickness(0, 0, 0, 12) };

            var topRow = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };

            var badgeBorder = new Border
            {
                CornerRadius = new CornerRadius(4),
                Padding = new Thickness(10, 3, 10, 3),
                Background = new SolidColorBrush(Color.FromRgb(42, 92, 170)),
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(10, 0, 0, 0)
            };
            _platformBadgeText = new TextBlock
            {
                Text = "PS5",
                FontWeight = FontWeights.Bold,
                Foreground = Brushes.White,
                FontSize = 12
            };
            badgeBorder.Child = _platformBadgeText;
            DockPanel.SetDock(badgeBorder, Dock.Right);
            topRow.Children.Add(badgeBorder);

            var titleText = new TextBlock
            {
                Text = _game.Name,
                FontSize = 18,
                FontWeight = FontWeights.Bold,
                TextTrimming = TextTrimming.CharacterEllipsis,
                VerticalAlignment = VerticalAlignment.Center
            };
            topRow.Children.Add(titleText);

            stack.Children.Add(topRow);

            var statsRow = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
            _percentText = new TextBlock
            {
                Text = "0%",
                FontWeight = FontWeights.Bold,
                VerticalAlignment = VerticalAlignment.Center
            };
            DockPanel.SetDock(_percentText, Dock.Right);
            statsRow.Children.Add(_percentText);

            _counterText = new TextBlock
            {
                Text = "0 / 55",
                Opacity = 0.85,
                VerticalAlignment = VerticalAlignment.Center
            };
            statsRow.Children.Add(_counterText);
            stack.Children.Add(statsRow);

            _progressBar = new ProgressBar
            {
                Height = 10,
                Minimum = 0,
                Maximum = 100,
                Value = 0
            };
            stack.Children.Add(_progressBar);

            return stack;
        }

        private UIElement BuildToolbar()
        {
            var row = new WrapPanel { Margin = new Thickness(0, 0, 0, 10) };

            _filterAllBtn = MakeButton(ResourceProvider.GetString("LOCLocalAchievementsRunnerFilterAll"), () => SetFilter(FilterMode.All));
            _filterUnlockedBtn = MakeButton(ResourceProvider.GetString("LOCLocalAchievementsRunnerFilterUnlocked"), () => SetFilter(FilterMode.Unlocked));
            _filterLockedBtn = MakeButton(ResourceProvider.GetString("LOCLocalAchievementsRunnerFilterLocked"), () => SetFilter(FilterMode.Locked));
            _revealHiddenBtn = MakeButton(ResourceProvider.GetString("LOCLocalAchievementsRunnerRevealHidden"), ToggleRevealHidden);
            var syncBtn = MakeButton(ResourceProvider.GetString("LOCLocalAchievementsRunnerSyncNow"), () => ReloadDataAsync(true));

            row.Children.Add(_filterAllBtn);
            row.Children.Add(_filterUnlockedBtn);
            row.Children.Add(_filterLockedBtn);
            row.Children.Add(_revealHiddenBtn);
            row.Children.Add(syncBtn);

            return row;
        }

        private static Button MakeButton(string text, Action onClick)
        {
            var btn = new Button
            {
                Content = text,
                Padding = new Thickness(12, 4, 12, 4),
                Margin = new Thickness(0, 0, 8, 6)
            };
            btn.Click += (s, e) => onClick();
            return btn;
        }

        private void SetFilter(FilterMode mode)
        {
            _filter = mode;
            RenderList();
        }

        private void ToggleRevealHidden()
        {
            _revealHidden = !_revealHidden;
            _revealHiddenBtn.Content = _revealHidden
                ? ResourceProvider.GetString("LOCLocalAchievementsRunnerHideSpoilers")
                : ResourceProvider.GetString("LOCLocalAchievementsRunnerRevealHidden");
            RenderList();
        }

        private void ReloadDataAsync(bool runSync)
        {
            Task.Run(() =>
            {
                CustomRunnerSyncReport report = null;
                if (runSync)
                {
                    report = _syncService.SyncGame(_game, _runnerExePaths, _platformMode, _customSavesPath);
                    if (report.NewlyUnlocked > 0 || report.RestoredFromState > 0)
                        _onChanged?.Invoke();
                }

                var db = _syncService.LoadSuccessStoryDatabase(_game.Id, out string loadError);
                var eval = Rage9StatsService.Evaluate(_runnerExePaths, _syncService.PluginUserDataPath, _customSavesPath);
                if (report != null && report.Progress != null && report.Progress.Count > 0)
                    eval.ProgressByNormalizedTitle = report.Progress;

                var items = db?.Items ?? new List<SuccessStoryAchievement>();
                string platform = CustomRunnerSyncService.DetectPlatform(items, _platformMode);

                _window.Dispatcher.BeginInvoke(new Action(() =>
                {
                    _items = items;
                    _progressMap = eval.ProgressByNormalizedTitle ?? new Dictionary<string, Rage9ProgressInfo>(StringComparer.OrdinalIgnoreCase);
                    UpdateHeader(platform);
                    RenderList(loadError);
                }));
            });
        }

        private void UpdateHeader(string platform)
        {
            int total = _items.Count;
            int unlocked = _items.Count(IsUnlocked);
            double pct = total > 0 ? (unlocked * 100.0 / total) : 0.0;

            _platformBadgeText.Text = platform;
            _counterText.Text = string.Format(ResourceProvider.GetString("LOCLocalAchievementsRunnerCounter"), unlocked, total);
            _percentText.Text = $"{pct:0.#}%";
            _progressBar.Value = pct;
        }

        private void RenderList(string error = null)
        {
            _listPanel.Children.Clear();

            if (!string.IsNullOrEmpty(error))
            {
                _listPanel.Children.Add(new TextBlock
                {
                    Text = error,
                    TextWrapping = TextWrapping.Wrap,
                    Margin = new Thickness(4, 12, 4, 12),
                    Opacity = 0.85
                });
                return;
            }

            var unlockedItems = _items.Where(IsUnlocked).OrderByDescending(a => a.DateUnlocked.Value).ToList();
            var lockedItems = _items.Where(a => !IsUnlocked(a)).ToList();

            if (_filter == FilterMode.All || _filter == FilterMode.Unlocked)
            {
                if (unlockedItems.Count > 0)
                {
                    _listPanel.Children.Add(BuildSectionHeader(
                        string.Format(ResourceProvider.GetString("LOCLocalAchievementsRunnerSectionUnlocked"), unlockedItems.Count)));

                    foreach (var ach in unlockedItems)
                        _listPanel.Children.Add(BuildAchievementRow(ach, true));
                }
            }

            if (_filter == FilterMode.All || _filter == FilterMode.Locked)
            {
                if (lockedItems.Count > 0)
                {
                    _listPanel.Children.Add(BuildSectionHeader(
                        string.Format(ResourceProvider.GetString("LOCLocalAchievementsRunnerSectionLocked"), lockedItems.Count)));

                    foreach (var ach in lockedItems)
                        _listPanel.Children.Add(BuildAchievementRow(ach, false));
                }
            }

            if (_listPanel.Children.Count == 0)
            {
                _listPanel.Children.Add(new TextBlock
                {
                    Text = ResourceProvider.GetString("LOCLocalAchievementsRunnerEmptyFilter"),
                    Margin = new Thickness(4, 16, 4, 16),
                    Opacity = 0.7
                });
            }
        }

        private static UIElement BuildSectionHeader(string title)
        {
            return new TextBlock
            {
                Text = title,
                FontSize = 14,
                FontWeight = FontWeights.Bold,
                Margin = new Thickness(0, 10, 0, 6)
            };
        }

        private UIElement BuildAchievementRow(SuccessStoryAchievement ach, bool unlocked)
        {
            bool maskSpoiler = !unlocked && ach.IsHidden == true && !_revealHidden;

            var card = new Border
            {
                BorderThickness = new Thickness(1),
                BorderBrush = new SolidColorBrush(Color.FromArgb(45, 160, 160, 160)),
                Background = new SolidColorBrush(unlocked ? Color.FromArgb(24, 70, 180, 110) : Color.FromArgb(14, 128, 128, 128)),
                CornerRadius = new CornerRadius(4),
                Padding = new Thickness(10, 8, 10, 8),
                Margin = new Thickness(0, 0, 0, 6)
            };

            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(52) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var img = new Image
            {
                Width = 44,
                Height = 44,
                Stretch = Stretch.UniformToFill,
                VerticalAlignment = VerticalAlignment.Center
            };
            string iconUrl = unlocked ? ach.UrlUnlocked : (string.IsNullOrEmpty(ach.UrlLocked) ? ach.UrlUnlocked : ach.UrlLocked);
            LoadIconAsync(img, iconUrl);
            Grid.SetColumn(img, 0);
            grid.Children.Add(img);

            var infoStack = new StackPanel
            {
                Margin = new Thickness(10, 0, 10, 0),
                VerticalAlignment = VerticalAlignment.Center
            };

            string displayName = maskSpoiler
                ? ResourceProvider.GetString("LOCLocalAchievementsRunnerHiddenTitle")
                : (ach.Name ?? ach.ApiName ?? "");

            string displayDesc = maskSpoiler
                ? ResourceProvider.GetString("LOCLocalAchievementsRunnerHiddenDesc")
                : (ach.Description ?? "");

            infoStack.Children.Add(new TextBlock
            {
                Text = displayName,
                FontWeight = FontWeights.SemiBold,
                TextWrapping = TextWrapping.Wrap
            });

            if (!string.IsNullOrWhiteSpace(displayDesc))
            {
                infoStack.Children.Add(new TextBlock
                {
                    Text = displayDesc,
                    Opacity = 0.78,
                    FontSize = 12,
                    TextWrapping = TextWrapping.Wrap,
                    Margin = new Thickness(0, 2, 0, 0)
                });
            }

            if (!unlocked)
            {
                string norm = CustomRunnerSyncService.NormalizeTitle(ach.Name);
                double progMin = 0.0, progMax = 0.0, progVal = 0.0;
                string progText = null;

                if (!string.IsNullOrEmpty(norm) && _progressMap.TryGetValue(norm, out var prog) && prog.Max > prog.Min && prog.Value > prog.Min)
                {
                    progMin = prog.Min;
                    progMax = prog.Max;
                    progVal = Math.Min(prog.Value, prog.Max);
                    progText = prog.DisplayText;
                }
                else if (ach.Progression != null && ach.Progression.Max > ach.Progression.Min && ach.Progression.Value > ach.Progression.Min)
                {
                    progMin = ach.Progression.Min;
                    progMax = ach.Progression.Max;
                    progVal = Math.Min(ach.Progression.Value, ach.Progression.Max);
                    double pct = ((progVal - progMin) * 100.0) / (progMax - progMin);
                    progText = $"{progVal:0.##} / {progMax:0.##} ({pct:0.#}%)";
                }

                if (progText != null)
                {
                    infoStack.Children.Add(new TextBlock
                    {
                        Text = string.Format(ResourceProvider.GetString("LOCLocalAchievementsRunnerStatProgress"), progText),
                        FontSize = 11,
                        Opacity = 0.85,
                        Margin = new Thickness(0, 3, 0, 2)
                    });

                    infoStack.Children.Add(new ProgressBar
                    {
                        Height = 5,
                        Minimum = progMin,
                        Maximum = progMax,
                        Value = progVal,
                        MaxWidth = 240,
                        HorizontalAlignment = HorizontalAlignment.Left
                    });
                }
            }

            Grid.SetColumn(infoStack, 1);
            grid.Children.Add(infoStack);

            var rightStack = new StackPanel
            {
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Right
            };

            if (unlocked && ach.DateUnlocked.HasValue)
            {
                rightStack.Children.Add(new TextBlock
                {
                    Text = ach.DateUnlocked.Value.ToString("yyyy-MM-dd HH:mm"),
                    FontSize = 11,
                    Opacity = 0.85,
                    HorizontalAlignment = HorizontalAlignment.Right,
                    Margin = new Thickness(0, 0, 0, 4)
                });
            }

            if (ach.GamerScore.HasValue && ach.GamerScore.Value > 0)
            {
                rightStack.Children.Add(new TextBlock
                {
                    Text = $"{ach.GamerScore.Value:0} G",
                    FontSize = 11,
                    FontWeight = FontWeights.Bold,
                    Opacity = 0.8,
                    HorizontalAlignment = HorizontalAlignment.Right
                });
            }

            Grid.SetColumn(rightStack, 2);
            grid.Children.Add(rightStack);

            card.Child = grid;
            return card;
        }

        private static void LoadIconAsync(Image img, string url)
        {
            if (string.IsNullOrWhiteSpace(url)) return;

            try
            {
                if (!Uri.TryCreate(url, UriKind.Absolute, out Uri uri)) return;
                var bmp = new BitmapImage();
                bmp.BeginInit();
                bmp.UriSource = uri;
                bmp.CacheOption = BitmapCacheOption.OnLoad;
                bmp.DecodePixelWidth = 48;
                bmp.EndInit();
                img.Source = bmp;
            }
            catch { }
        }

        private static bool IsUnlocked(SuccessStoryAchievement ach)
        {
            return ach != null && ach.DateUnlocked.HasValue && ach.DateUnlocked.Value.Year > 2000;
        }
    }
}
