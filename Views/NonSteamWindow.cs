using LocalAchievements.Services;
using LocalAchievements.Services.NonSteam;
using Microsoft.Win32;
using Playnite.SDK;
using Playnite.SDK.Models;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using static LocalAchievements.Services.NonSteam.Messages;

namespace LocalAchievements.Views
{
    internal sealed class NonSteamWindow
    {
        private readonly IPlayniteAPI api;
        private readonly Window window;
        private readonly StackPanel body = new StackPanel { Margin = new Thickness(20) };
        private readonly ComboBox mode = new ComboBox();
        private readonly ComboBox entries = new ComboBox();
        private readonly ComboBox actions = new ComboBox();
        private readonly ComboBox time = new ComboBox();
        private readonly ComboBox repair = new ComboBox();
        private readonly TextBlock details = Label("");
        private readonly TextBlock protectedExeWarning = new TextBlock
        {
            Text = T("ProtectedExeWarning"),
            TextWrapping = TextWrapping.Wrap,
            Foreground = new SolidColorBrush(Color.FromRgb(245, 194, 107)),
            Margin = new Thickness(0, 4, 0, 4),
            Visibility = Visibility.Collapsed
        };
        private readonly TextBlock totals = Label("");
        private readonly TextBox watch = new TextBox();
        private readonly TextBox delay = new TextBox();
        private readonly TextBox customArguments = new TextBox();
        private readonly TextBlock customArgumentsLabel = Label(T("Arguments"));
        private readonly CheckBox launch = Option("Launch");
        private readonly CheckBox routeExtra = Option("RouteExtraActions");
        private readonly CheckBox sessions = Option("Record");
        private readonly CheckBox automatic = Option("Automatic");
        private readonly CheckBox snapshot = Option("Snapshot");
        private readonly WrapPanel artPanel = new WrapPanel();
        private Integration plan;
        private List<ShortcutFile.Node> candidates;
        private List<GameAction> repairs;
        private bool busy;
        private Button reviewButton;
        private Func<string> getSgdbKey;
        private Action<string> saveSgdbKey;

        internal NonSteamWindow(IPlayniteAPI api)
        {
            this.api = api;
            window = api.Dialogs.CreateWindow(new WindowCreationOptions { ShowMaximizeButton = true });
            window.Owner = api.Dialogs.GetCurrentAppWindow();
            window.WindowStartupLocation = WindowStartupLocation.CenterOwner;
            window.Title = T("Title");
            window.Width = Math.Min(810, SystemParameters.WorkArea.Width);
            window.Height = Math.Min(835, SystemParameters.WorkArea.Height);
            window.Content = new ScrollViewer { Content = body, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            window.Closing += (s, e) => e.Cancel = busy;
        }

        private static TextBlock Label(string text) => new TextBlock
        {
            Text = text, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 4)
        };

        private static CheckBox Option(string key) => new CheckBox
        {
            Content = T(key), Margin = new Thickness(0, 6, 0, 3)
        };

        private static Button ButtonFor(string key, Action click)
        {
            var button = new Button { Content = T(key), Padding = new Thickness(12, 5, 12, 5), Margin = new Thickness(0, 6, 8, 2) };
            button.Click += (s, e) => click();
            return button;
        }

        private async void Run(Func<Task> work)
        {
            if (busy) return;
            busy = true;
            body.IsEnabled = false;
            try { await work(); }
            catch (Exception error)
            {
                AdvancedLogger.Log("[NonSteam] UI operation failed: " + AdvancedLogger.FormatException(error));
                string message = error is InvalidOperationException || error is IOException && !(error is InvalidDataException)
                    ? error.Message : T("Invalid");
                api.Dialogs.ShowErrorMessage(message, T("Title"));
            }
            finally { busy = false; body.IsEnabled = true; }
        }

        internal void Open(Game game, string folder, string progressPath, bool selectArt, Func<string> getSgdbKey = null, Action<string> saveSgdbKey = null)
        {
            this.getSgdbKey = getSgdbKey;
            this.saveSgdbKey = saveSgdbKey;
            body.Children.Add(new TextBlock { Text = game.Name, FontSize = 21, FontWeight = FontWeights.Bold });
            var account = new ComboBox();
            body.Children.Add(Label(T("Account")));
            body.Children.Add(account);
            var next = new Button { Content = T("Next"), Margin = new Thickness(0, 8, 0, 4) };
            var quick = new Button { Margin = new Thickness(8, 8, 0, 4), Visibility = Visibility.Collapsed };
            var choices = new DockPanel();
            DockPanel.SetDock(quick, Dock.Right);
            choices.Children.Add(quick);
            choices.Children.Add(next);
            body.Children.Add(choices);
            var refreshInfo = new Button { Content = T("RefreshInfo"), Margin = new Thickness(0, 4, 0, 4), Visibility = Visibility.Collapsed };
            body.Children.Add(refreshInfo);
            window.Loaded += (s, e) => Run(async () =>
            {
                var target = await Task.Run(SteamTarget.Detect);
                Require(target.Accounts.Count > 0, "AccountError");
                account.ItemsSource = target.Accounts;
                uint preferred = target.Active != 0 ? target.Active : target.Recent;
                if (preferred != 0) account.SelectedItem = preferred;
                else if (target.Accounts.Count == 1) account.SelectedIndex = 0;
                async Task DetectAction()
                {
                    quick.Visibility = refreshInfo.Visibility = Visibility.Collapsed;
                    if (!(account.SelectedItem is uint id)) return;
                    var operation = await Task.Run(() => Integration.QuickAction(folder, target, id, game.Id));
                    if (!operation.HasValue) return;
                    quick.Tag = operation.Value;
                    quick.Content = T(operation == Operation.Remove ? "QuickRemove" : "QuickRestore");
                    quick.Visibility = Visibility.Visible;
                    if (operation == Operation.Remove) refreshInfo.Visibility = Visibility.Visible;
                }
                account.SelectionChanged += (sender, args) => Run(DetectAction);
                quick.Click += (sender, args) => Run(async () =>
                {
                    uint id = (uint)account.SelectedItem;
                    var operation = (Operation)quick.Tag;
                    plan = await Task.Run(() =>
                    {
                        var current = SteamTarget.Detect();
                        Require(target.Valid(current, id) && Integration.QuickAction(folder, current, id, game.Id) == operation, "Changed");
                        return new Integration(api, game, folder, current, id, progressPath) { Mode = operation };
                    });
                    await ConfirmAndApply(T(operation.ToString()), quick);
                });
                refreshInfo.Click += (sender, args) => Run(async () =>
                {
                    uint id = (uint)account.SelectedItem;
                    plan = await Task.Run(() =>
                    {
                        var current = SteamTarget.Detect();
                        Require(target.Valid(current, id) && Integration.QuickAction(folder, current, id, game.Id) == Operation.Remove, "Changed");
                        return new Integration(api, game, folder, current, id, progressPath) { Mode = Operation.RefreshInfo };
                    });
                    await ConfirmAndApply(T("RefreshInfo"), refreshInfo);
                });
                next.Click += (sender, args) => Run(async () =>
                {
                    Require(account.SelectedItem != null, "AccountError");
                    uint id = (uint)account.SelectedItem;
                    Require(target.Valid(target, id), "AccountError");
                    plan = await Task.Run(() => new Integration(api, game, folder, target, id, progressPath));
                    account.IsEnabled = false;
                    choices.Visibility = refreshInfo.Visibility = Visibility.Collapsed;
                    Build(selectArt);
                });
                await DetectAction();
            });
            window.ShowDialog();
        }

        private void Field(string key, UIElement control)
        {
            body.Children.Add(Label(T(key)));
            body.Children.Add(control);
        }

        private void Build(bool selectArt)
        {
            foreach (Operation operation in Enum.GetValues(typeof(Operation))) mode.Items.Add(T(operation.ToString()));
            Field("Task", mode);
            Field("Entry", entries);
            Field("Action", actions);
            actions.ItemsSource = plan.Actions;
            var chooseExecutable = ButtonFor("ChooseExecutable", () => ChooseExecutable(selectArt));
            var manualExecutable = ButtonFor("ManualExecutable", () => EnterExecutableManually(selectArt));
            var exeButtons = new WrapPanel();
            exeButtons.Children.Add(chooseExecutable);
            exeButtons.Children.Add(manualExecutable);
            body.Children.Add(exeButtons);
            body.Children.Add(customArgumentsLabel);
            body.Children.Add(customArguments);
            customArgumentsLabel.Visibility = customArguments.Visibility = Visibility.Collapsed;
            body.Children.Add(details);
            body.Children.Add(protectedExeWarning);
            body.Children.Add(launch);
            body.Children.Add(routeExtra);
            launch.Checked += (s, e) => routeExtra.IsEnabled = mode.SelectedIndex < 3;
            launch.Unchecked += (s, e) => { routeExtra.IsChecked = false; routeExtra.IsEnabled = false; };
            Field("Watch", watch);
            Field("Delay", delay);
            repairs = plan.Game.GameActions?.Where(a => a.Type == GameActionType.URL &&
                (a.Path ?? "").IndexOf("rungameid", StringComparison.OrdinalIgnoreCase) >= 0 &&
                a.Path != plan.Previous?.Managed?.Path).ToList() ?? new List<GameAction>();
            repair.Items.Add(T("Keep"));
            foreach (var item in repairs) repair.Items.Add(item.Name + " · " + item.Path);
            int preferredRepair = repairs.FindIndex(a => a.IsPlayAction);
            repair.SelectedIndex = repairs.Count > 0 ? (preferredRepair >= 0 ? preferredRepair + 1 : 1) : 0;
            if (repairs.Count > 0) Field("Repair", repair);
            Field("Art", artPanel);
            body.Children.Add(totals);
            foreach (string key in new[] { "Keep", "Import", "Export" }) time.Items.Add(T(key));
            time.SelectedIndex = plan.TimeMode;
            Field("Hours", time);
            body.Children.Add(automatic);
            automatic.IsChecked = plan.ImportHigher;
            body.Children.Add(sessions);
            body.Children.Add(snapshot);
            sessions.IsChecked = plan.Record;
            snapshot.IsChecked = plan.Snapshot;
            launch.IsChecked = plan.UseSteam;
            routeExtra.IsChecked = plan.RouteExtraActions;
            routeExtra.IsEnabled = plan.UseSteam;
            var buttons = new WrapPanel();
            reviewButton = ButtonFor("Review", () => Run(Review));
            buttons.Children.Add(reviewButton);
            buttons.Children.Add(ButtonFor("Diagnostic", () => Run(async () =>
                api.Dialogs.ShowMessage(await Task.Run(plan.Report), T("Title")))));
            if (plan.Previous?.Managed != null)
                buttons.Children.Add(ButtonFor("Test", () => Run(async () =>
                {
                    await Task.Run(plan.ValidateLaunch);
                    if (api.Dialogs.ShowMessage(T("TestConfirm"), T("Title"), MessageBoxButton.YesNo) == MessageBoxResult.Yes)
                        api.StartGame(plan.Game.Id);
                })));
            body.Children.Add(buttons);
            actions.SelectionChanged += (s, e) =>
            {
                plan.Selected = actions.SelectedItem as Launch;
                bool custom = plan.Selected?.CustomSelection == true;
                customArgumentsLabel.Visibility = customArguments.Visibility = custom ? Visibility.Visible : Visibility.Collapsed;
                reviewButton.IsEnabled = mode.SelectedIndex >= 3 || plan.Selected != null;
                if (plan.Selected == null)
                {
                    details.Text = T("NoAction");
                    protectedExeWarning.Visibility = Visibility.Collapsed;
                    return;
                }
                if (custom) customArguments.Text = plan.Selected.Args;
                details.Text = plan.Selected.Directory + "\n" + plan.Selected.Args;
                bool warnProtected = Launch.IsProtectedStorePath(plan.Selected.Exe) &&
                    !Path.GetFileName(plan.Selected.Exe).Equals("gamelaunchhelper.exe", StringComparison.OrdinalIgnoreCase);
                protectedExeWarning.Visibility = warnProtected ? Visibility.Visible : Visibility.Collapsed;
                bool sameExe = plan.Previous != null &&
                    string.Equals(plan.Selected.Exe, plan.Previous.Exe, StringComparison.OrdinalIgnoreCase);
                string savedWatch = plan.Previous?.Managed?.TrackingPath;
                watch.Text = sameExe && !string.IsNullOrWhiteSpace(savedWatch) && Directory.Exists(savedWatch)
                    ? savedWatch
                    : plan.Selected.Watch;
                delay.Text = (sameExe && plan.Previous.Managed != null
                    ? plan.Previous.Managed.InitialTrackingDelay
                    : plan.Selected.Delay).ToString();
                if (mode.SelectedIndex >= 0) Run(() => Refresh(selectArt));
            };
            actions.SelectedItem = plan.Selected;
            if (plan.Selected == null) details.Text = T("NoAction");
            entries.SelectionChanged += (s, e) =>
            {
                if (entries.SelectedIndex < 0) return;
                plan.Existing = entries.SelectedIndex == 0 ? null : candidates[entries.SelectedIndex - 1];
                Run(() => Refresh(selectArt));
            };
            mode.SelectionChanged += (s, e) => Run(async () =>
            {
                plan.Mode = (Operation)mode.SelectedIndex;
                reviewButton.Content = T(plan.Mode == Operation.Save && plan.Previous != null ? "ReviewUpdate" : "Review");
                plan.Existing = null;
                entries.Items.Clear();
                bool editing = mode.SelectedIndex < 3;
                reviewButton.IsEnabled = !editing || plan.Selected != null;
                chooseExecutable.IsEnabled = editing;
                manualExecutable.IsEnabled = editing;
                customArguments.IsEnabled = editing;
                foreach (var control in new Control[] { actions, launch, watch, delay, repair, time, automatic, sessions })
                    control.IsEnabled = editing;
                routeExtra.IsEnabled = editing && launch.IsChecked == true;
                snapshot.IsEnabled = editing;
                artPanel.IsEnabled = editing;
                candidates = plan.Mode == Operation.Recover ? await Task.Run(plan.LostEntries) : plan.FileData.Entries;
                entries.Items.Add(T("None"));
                foreach (var node in candidates) entries.Items.Add(node.Text("AppName") + " · " + node.Id + " · " + node.Text("Exe"));
                entries.IsEnabled = plan.Mode == Operation.Recover || plan.Mode == Operation.Bind;
                var match = candidates.FirstOrDefault(n => n.Id == plan.Previous?.Id);
                if (plan.Previous == null || plan.Mode == Operation.Recover)
                    match = candidates.FirstOrDefault(n => plan.Selected?.Matches(n) == true && n.Text("AppName") == plan.Game.Name);
                entries.SelectedIndex = candidates.IndexOf(match) + 1;
                await Refresh(selectArt);
            });
            window.Dispatcher.BeginInvoke(new Action(() =>
                mode.SelectedIndex = plan.Previous == null && plan.Existing != null ? 1 : 0));
        }

        private void ChooseExecutable(bool selectArt)
        {
            Run(async () =>
            {
                var dialog = new OpenFileDialog
                {
                    Filter = "Executable or shortcut (*.exe;*.lnk)|*.exe;*.lnk",
                    CheckFileExists = false,
                    ValidateNames = false,
                    DereferenceLinks = false
                };
                if (!string.IsNullOrWhiteSpace(plan.Game.InstallDirectory))
                {
                    string contentDir = Path.Combine(plan.Game.InstallDirectory, "Content");
                    if (Directory.Exists(contentDir)) dialog.InitialDirectory = contentDir;
                    else if (Directory.Exists(plan.Game.InstallDirectory)) dialog.InitialDirectory = plan.Game.InstallDirectory;
                }
                if (dialog.ShowDialog(window) != true) return;
                await AddCustomExecutablePath(dialog.FileName, "", selectArt);
            });
        }

        private void EnterExecutableManually(bool selectArt)
        {
            Run(async () =>
            {
                string defaultPath = plan.Selected?.Exe ?? "";
                if (string.IsNullOrWhiteSpace(defaultPath) && !string.IsNullOrWhiteSpace(plan.Game.InstallDirectory))
                {
                    string helper = Path.Combine(plan.Game.InstallDirectory, "Content", "gamelaunchhelper.exe");
                    defaultPath = File.Exists(helper) ? helper : plan.Game.InstallDirectory;
                }
                var input = api.Dialogs.SelectString(T("ManualExecutableHint"), T("ManualExecutableTitle"), defaultPath);
                if (input == null || !input.Result || string.IsNullOrWhiteSpace(input.SelectedString)) return;
                await AddCustomExecutablePath(input.SelectedString, "", selectArt);
            });
        }

        private async Task AddCustomExecutablePath(string rawPath, string extraArgs, bool selectArt)
        {
            string cleaned = (rawPath ?? "").Trim().Trim('"');
            string args = extraArgs ?? "";
            if (cleaned.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase))
            {
                var resolved = await Task.Run(() => Launch.ResolveShortcutLink(cleaned));
                if (resolved == null || !resolved.Item1.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                {
                    api.Dialogs.ShowMessage(T("ShortcutNoExe"), T("Title"));
                    return;
                }
                cleaned = resolved.Item1;
                if (string.IsNullOrWhiteSpace(args)) args = resolved.Item2;
            }
            var source = new GameAction
            {
                Name = Path.GetFileName(cleaned),
                Type = GameActionType.File,
                Path = cleaned,
                Arguments = args,
                WorkingDir = Path.GetDirectoryName(cleaned),
                IsPlayAction = true
            };
            var selected = await Task.Run(() => Launch.Resolve(api, plan.Game, source));
            selected.CustomSelection = true;
            plan.Actions.Add(selected);
            actions.Items.Refresh();
            actions.SelectedItem = selected;
            await Refresh(selectArt);
        }

        private async Task Refresh(bool selectArt)
        {
            uint id = plan.Existing?.Id ?? plan.Previous?.Id ??
                (plan.Selected == null ? 0 : ShortcutFile.GenerateId(plan.Selected.Exe, plan.Game.Name));
            var data = await Task.Run(() =>
            {
                ulong? minutes = null;
                try { if (id != 0) minutes = plan.SteamMinutes(id); }
                catch (Exception ex) { AdvancedLogger.Log("[NonSteam] localconfig.vdf: " + AdvancedLogger.FormatException(ex)); }
                var images = new List<Artwork>();
                foreach (var original in plan.Sources)
                {
                    var image = original;
                    if (plan.Mode == Operation.Recover && id != 0)
                    {
                        string path = Artwork.Existing(Path.Combine(plan.Lost, "grid"), id, original.Suffix);
                        if (path != null) image = Artwork.Load(path, original.Suffix);
                    }
                    image.Selected = selectArt && image.Bytes != null && Artwork.Existing(plan.Grid, id, image.Suffix) == null &&
                        (image.Suffix != "_icon" || string.IsNullOrWhiteSpace(plan.Existing?.Text("icon")));
                    images.Add(image);
                }
                return new { minutes, images };
            });
            totals.Text = string.Format(T("Totals"), plan.Seconds / 60, data.minutes?.ToString() ?? "—",
                plan.Achievements?["Items"]?.Count().ToString() ?? "—");
            artPanel.Children.Clear();
            for (int i = 0; i < data.images.Count; i++) AddArt(i, data.images[i]);
        }

        private void AddArt(int index, Artwork image)
        {
            var card = new StackPanel { Width = 139, Margin = new Thickness(0, 4, 8, 4) };
            var check = Option(Artwork.Labels[index]);
            var preview = new Image { Height = 88, Stretch = Stretch.Uniform };
            void Display(Artwork art)
            {
                plan.Images[index] = art;
                preview.Source = art.Preview;
                preview.ToolTip = art.PathName;
                check.IsEnabled = art.Bytes != null;
                check.IsChecked = art.Selected;
            }
            Display(image);
            check.Checked += (s, e) => plan.Images[index].Selected = true;
            check.Unchecked += (s, e) => plan.Images[index].Selected = false;
            card.Children.Add(check);
            card.Children.Add(preview);
            card.Children.Add(ButtonFor("Browse", () => Run(async () =>
            {
                var dialog = new OpenFileDialog { Filter = "PNG, JPEG, ICO, BMP, TIFF|*.png;*.jpg;*.jpeg;*.ico;*.bmp;*.tiff" };
                if (dialog.ShowDialog(window) != true) return;
                var chosen = await Task.Run(() => Artwork.Load(dialog.FileName, image.Suffix));
                chosen.Selected = true;
                Display(chosen);
            })));
            card.Children.Add(ButtonFor("SearchOnline", () =>
            {
                var picker = new ArtworkPickerWindow(api, plan.Game.Name, index, image.Suffix, getSgdbKey, saveSgdbKey);
                var chosen = picker.ShowPicker();
                if (chosen != null) Display(chosen);
            }));
            artPanel.Children.Add(card);
        }

        private async Task Review()
        {
            if (mode.SelectedIndex < 3)
            {
                Require(plan.Selected != null, "ActionError");
                if (plan.Selected.CustomSelection)
                {
                    var original = plan.Selected.Original.GetCopy();
                    original.Arguments = customArguments.Text;
                    var selected = Launch.Resolve(api, plan.Game, original);
                    selected.CustomSelection = true;
                    plan.Selected = selected;
                }
            }
            plan.UseSteam = launch.IsChecked == true;
            plan.RouteExtraActions = plan.UseSteam && routeExtra.IsChecked == true;
            plan.Record = sessions.IsChecked == true;
            plan.ImportHigher = automatic.IsChecked == true;
            plan.Snapshot = snapshot.IsChecked == true;
            plan.TimeMode = mode.SelectedIndex < 3 ? time.SelectedIndex : 0;
            if (mode.SelectedIndex < 3 && plan.Selected != null && plan.UseSteam)
            {
                plan.Selected.Watch = (watch.Text ?? "").Trim().Trim('"');
                Require(int.TryParse((delay.Text ?? "").Trim(), out plan.Selected.Delay), "TrackingError");
            }
            plan.Repair = repair.SelectedIndex > 0 ? repairs[repair.SelectedIndex - 1] : null;
            await ConfirmAndApply(mode.Text, reviewButton);
        }

        private async Task ConfirmAndApply(string operation, Button button)
        {
            bool editing = plan.Mode == Operation.Save || plan.Mode == Operation.Bind || plan.Mode == Operation.Recover;
            try
            {
                await Task.Run(plan.Prepare);
                var hours = plan.ChangesBackupTime ? T(plan.Mode == Operation.Remove ? "PriorTime" : "BackupTime") :
                    plan.TimeMode == 0 ? T("Keep") : time.Text;
                var summary = plan.Mode == Operation.RefreshInfo ? T("RefreshInfoConfirm") + "\n\n" + plan.Game.Name :
                    (plan.Mode == Operation.Remove || plan.Mode == Operation.UndoRemove ? T("RemovalInfo") + "\n" : "") +
                    (plan.WritesSteam ? T("AutoClose") + "\n" : "") +
                    (plan.CreatesShortcut ? T("AutoStart") + "\n" : "") +
                    string.Format(T("Confirm"), operation, plan.Account, plan.Game.Name, plan.Id,
                    string.Join("\n", plan.ReviewPaths()), hours,
                    plan.UseSteam && editing ? ShortcutFile.Url(plan.Id) : "—");
                if (editing)
                {
                    summary += "\n" + totals.Text + "\n" + plan.Selected.Exe + "\n" + plan.Selected.Directory;
                    summary += "\n" + T("Automatic") + " · " + (plan.ImportHigher ? "✓" : "—");
                    summary += "\n" + T("Record") + " · " + (plan.Record ? "✓" : "—");
                    summary += "\n" + T("Snapshot") + " · " + (plan.Snapshot ? "✓" : "—");
                    if (plan.UseSteam && plan.Repair != null) summary += "\n" + T("Repair") + " · " + plan.Repair.Name;
                }
                if (api.Dialogs.ShowMessage(summary, T("Title"), MessageBoxButton.YesNo) != MessageBoxResult.Yes) return;
                if (plan.WritesSteam) button.Content = T("Applying");
                var result = await Task.Run(plan.Apply);
                var message = result == ApplyResult.SteamStarted ? "Started" :
                    result == ApplyResult.SteamStartFailed ? "StartFailed" : "Done";
                if (plan.Mode == Operation.RefreshInfo) message = "RefreshInfoDone";
                api.Dialogs.ShowMessage(T(message), T("Title"), MessageBoxButton.OK,
                    result == ApplyResult.SteamStartFailed ? MessageBoxImage.Warning : MessageBoxImage.Information);
            }
            finally
            {
                busy = false;
                window.Close();
            }
        }
    }
}
