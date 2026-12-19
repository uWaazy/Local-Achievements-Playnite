using LocalAchievements.Services;
using LocalAchievements.Services.NonSteam;
using Playnite.SDK;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using static LocalAchievements.Services.NonSteam.Messages;

namespace LocalAchievements.Views
{
    internal sealed class ArtworkPickerWindow
    {
        private readonly IPlayniteAPI api;
        private readonly int slotIndex;
        private readonly string suffix;
        private readonly Func<string> getSgdbKey;
        private readonly Action<string> saveSgdbKey;
        private readonly Window window;
        private readonly TextBox searchBox = new TextBox { Padding = new Thickness(6, 4, 6, 4), MinWidth = 280 };
        private readonly ComboBox matchBox = new ComboBox { MinWidth = 280 };
        private readonly TextBox apiKeyBox = new TextBox { Padding = new Thickness(6, 4, 6, 4), MinWidth = 260 };
        private readonly TextBlock statusText = new TextBlock { Margin = new Thickness(0, 4, 0, 6), Opacity = 0.78, TextWrapping = TextWrapping.Wrap };
        private readonly WrapPanel resultsPanel = new WrapPanel();
        private CancellationTokenSource loadCts;
        private Artwork chosen;
        private bool busy;

        internal ArtworkPickerWindow(IPlayniteAPI api, string gameName, int slotIndex, string suffix, Func<string> getSgdbKey, Action<string> saveSgdbKey)
        {
            this.api = api;
            this.slotIndex = slotIndex;
            this.suffix = suffix;
            this.getSgdbKey = getSgdbKey;
            this.saveSgdbKey = saveSgdbKey;

            window = api.Dialogs.CreateWindow(new WindowCreationOptions { ShowMaximizeButton = true });
            window.Owner = api.Dialogs.GetCurrentAppWindow();
            window.WindowStartupLocation = WindowStartupLocation.CenterOwner;
            window.Title = string.Format(T("ArtSearchTitle"), T(Artwork.Labels[slotIndex]));
            window.Width = Math.Min(860, SystemParameters.WorkArea.Width * 0.9);
            window.Height = Math.Min(680, SystemParameters.WorkArea.Height * 0.9);

            searchBox.Text = gameName ?? string.Empty;
            apiKeyBox.Text = ArtworkSearchService.ResolveSteamGridDbKey(getSgdbKey?.Invoke(), api.Paths.ConfigurationPath);

            var root = new DockPanel { Margin = new Thickness(16) };
            var header = new StackPanel { Margin = new Thickness(0, 0, 0, 8) };

            var searchRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 6) };
            var searchBtn = new Button { Content = T("ArtSearchButton"), Padding = new Thickness(14, 4, 14, 4), Margin = new Thickness(8, 0, 0, 0) };
            searchBtn.Click += (s, e) => RunSearch();
            searchBox.KeyDown += (s, e) => { if (e.Key == Key.Enter) RunSearch(); };
            searchRow.Children.Add(searchBox);
            searchRow.Children.Add(searchBtn);
            header.Children.Add(searchRow);

            var matchRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 6) };
            matchRow.Children.Add(new TextBlock { Text = T("ArtSearchMatch"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) });
            matchBox.SelectionChanged += (s, e) =>
            {
                if (matchBox.SelectedItem is ArtworkSearchGame game) LoadArtworkFor(game);
            };
            matchRow.Children.Add(matchBox);
            header.Children.Add(matchRow);

            var keyRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 4) };
            keyRow.Children.Add(new TextBlock { Text = T("ArtSearchApiKey"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) });
            var saveKeyBtn = new Button { Content = T("ArtSearchSaveKey"), Padding = new Thickness(10, 3, 10, 3), Margin = new Thickness(8, 0, 0, 0) };
            saveKeyBtn.Click += (s, e) =>
            {
                saveSgdbKey?.Invoke((apiKeyBox.Text ?? string.Empty).Trim());
                RunSearch();
            };
            var getKeyBtn = new Button { Content = T("ArtSearchGetKey"), Padding = new Thickness(10, 3, 10, 3), Margin = new Thickness(6, 0, 0, 0) };
            getKeyBtn.Click += (s, e) =>
            {
                try { using (Process.Start(new ProcessStartInfo("https://www.steamgriddb.com/profile/preferences/api") { UseShellExecute = true })) { } }
                catch { }
            };
            keyRow.Children.Add(apiKeyBox);
            keyRow.Children.Add(saveKeyBtn);
            keyRow.Children.Add(getKeyBtn);
            header.Children.Add(keyRow);
            header.Children.Add(statusText);

            DockPanel.SetDock(header, Dock.Top);
            root.Children.Add(header);

            var scroll = new ScrollViewer
            {
                Content = resultsPanel,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto
            };
            root.Children.Add(scroll);
            window.Content = root;

            window.Loaded += (s, e) => RunSearch();
            window.Closing += (s, e) =>
            {
                if (busy) { e.Cancel = true; return; }
                loadCts?.Cancel();
            };
        }

        internal Artwork ShowPicker()
        {
            window.ShowDialog();
            return chosen;
        }

        private string CurrentKey() =>
            ArtworkSearchService.ResolveSteamGridDbKey(apiKeyBox.Text, api.Paths.ConfigurationPath);

        private async void RunSearch()
        {
            string query = (searchBox.Text ?? string.Empty).Trim();
            if (string.IsNullOrEmpty(query)) return;

            loadCts?.Cancel();
            loadCts = new CancellationTokenSource();
            var token = loadCts.Token;

            statusText.Text = T("ArtSearchLoading");
            matchBox.ItemsSource = null;
            resultsPanel.Children.Clear();

            string key = CurrentKey();
            var games = await Task.Run(() => ArtworkSearchService.SearchGames(query, key));
            if (token.IsCancellationRequested) return;

            matchBox.ItemsSource = games;
            if (games.Count == 0)
            {
                statusText.Text = string.IsNullOrWhiteSpace(key) ? T("ArtSearchNoKeyEmpty") : T("ArtSearchEmpty");
                return;
            }
            matchBox.SelectedIndex = 0;
        }

        private async void LoadArtworkFor(ArtworkSearchGame game)
        {
            loadCts?.Cancel();
            loadCts = new CancellationTokenSource();
            var token = loadCts.Token;

            statusText.Text = T("ArtSearchLoading");
            resultsPanel.Children.Clear();

            string key = CurrentKey();
            var items = await Task.Run(() => ArtworkSearchService.FetchCandidates(game, slotIndex, key));
            if (token.IsCancellationRequested) return;

            if (items.Count == 0)
            {
                statusText.Text = string.IsNullOrWhiteSpace(key) ? T("ArtSearchNoKeyEmpty") : T("ArtSearchEmpty");
                return;
            }

            statusText.Text = string.Format(T("ArtSearchCount"), items.Count, game.Name);
            foreach (var item in items)
            {
                AddCandidateCard(item, token);
            }
        }

        private void AddCandidateCard(ArtworkCandidate candidate, CancellationToken token)
        {
            double cardWidth = slotIndex == 0 ? 150 : (slotIndex == 4 ? 120 : 230);
            double imgHeight = slotIndex == 0 ? 190 : (slotIndex == 4 ? 90 : 112);

            var img = new Image { Height = imgHeight, Stretch = Stretch.Uniform };
            var caption = new TextBlock
            {
                Text = candidate.Label,
                FontSize = 11,
                Opacity = 0.8,
                Margin = new Thickness(0, 6, 0, 0),
                HorizontalAlignment = HorizontalAlignment.Center
            };

            var stack = new StackPanel();
            stack.Children.Add(img);
            stack.Children.Add(caption);

            var btn = new Button
            {
                Content = stack,
                Width = cardWidth,
                Padding = new Thickness(8),
                Margin = new Thickness(0, 0, 10, 10),
                ToolTip = candidate.Url,
                Cursor = Cursors.Hand
            };
            btn.Click += (s, e) => SelectCandidate(candidate);
            resultsPanel.Children.Add(btn);

            Task.Run(() =>
            {
                try
                {
                    if (token.IsCancellationRequested) return;
                    byte[] bytes = ArtworkSearchService.DownloadBytes(candidate.ThumbUrl);
                    if (bytes == null || token.IsCancellationRequested) return;
                    using (var ms = new MemoryStream(bytes))
                    {
                        var bmp = new BitmapImage();
                        bmp.BeginInit();
                        bmp.CacheOption = BitmapCacheOption.OnLoad;
                        bmp.DecodePixelWidth = (int)cardWidth * 2;
                        bmp.StreamSource = ms;
                        bmp.EndInit();
                        bmp.Freeze();
                        window.Dispatcher.BeginInvoke(new Action(() =>
                        {
                            if (!token.IsCancellationRequested) img.Source = bmp;
                        }));
                    }
                }
                catch { }
            }, token);
        }

        private async void SelectCandidate(ArtworkCandidate candidate)
        {
            if (busy) return;
            busy = true;
            window.IsEnabled = false;
            statusText.Text = T("ArtSearchDownloading");
            try
            {
                var art = await Task.Run(() =>
                {
                    byte[] bytes = ArtworkSearchService.DownloadBytes(candidate.Url);
                    if (bytes == null || bytes.Length == 0) return null;
                    return Artwork.LoadBytes(bytes, suffix, candidate.Url);
                });
                if (art?.Bytes == null)
                {
                    api.Dialogs.ShowErrorMessage(T("ArtSearchDownloadFailed"), T("Title"));
                    return;
                }
                art.Selected = true;
                chosen = art;
                busy = false;
                window.Close();
            }
            catch (Exception ex)
            {
                AdvancedLogger.Log("[NonSteam] Artwork download failed: " + ex.Message);
                api.Dialogs.ShowErrorMessage(T("ArtSearchDownloadFailed"), T("Title"));
            }
            finally
            {
                busy = false;
                window.IsEnabled = true;
            }
        }
    }
}
