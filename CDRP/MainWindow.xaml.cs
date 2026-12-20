using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using CDRP.Core.Detection;
using CDRP.Core.Models;
using CDRP.Core.Tracking;
using CDRP.Services;
using Forms = System.Windows.Forms;

namespace CDRP
{
    public partial class MainWindow : Window
    {
        private static readonly ImageSource Logo =
            BitmapFrame.Create(new Uri("pack://application:,,,/CDRP_icon.ico", UriKind.Absolute));

        private readonly AppController _controller;
        private readonly Forms.NotifyIcon _tray;
        private readonly Forms.ToolStripMenuItem _trayHideItem;
        private readonly List<(CheckBox Box, Func<AppSettings, bool> Get, Action<AppSettings, bool> Set)> _settingChecks;
        private string? _coverUrl = "";
        private bool _exiting;
        private bool _trayTipShown;

        internal MainWindow(AppController controller)
        {
            _controller = controller;
            InitializeComponent();

            _settingChecks = new()
            {
                (UseSteamCheck, s => s.UseSteamLibrary, (s, v) => s.UseSteamLibrary = v),
                (UseDiscordDbCheck, s => s.UseDiscordDatabase, (s, v) => s.UseDiscordDatabase = v),
                (UseVndbCheck, s => s.UseVndb, (s, v) => s.UseVndb = v),
                (ShowPausedCheck, s => s.ShowPausedState, (s, v) => s.ShowPausedState = v),
                (ShowButtonsCheck, s => s.ShowButtons, (s, v) => s.ShowButtons = v),
                (HideSuggestiveCheck, s => s.HideSuggestiveCovers, (s, v) => s.HideSuggestiveCovers = v),
                (StartMinimizedCheck, s => s.StartMinimized, (s, v) => s.StartMinimized = v),
                (MinimizeToTrayCheck, s => s.MinimizeToTray, (s, v) => s.MinimizeToTray = v),
            };
            foreach (var (box, get, set) in _settingChecks)
            {
                box.IsChecked = get(controller.Settings);
                box.Click += (_, _) =>
                {
                    set(_controller.Settings, box.IsChecked == true);
                    _controller.ApplySettings();
                };
            }
            StartWithWindowsCheck.IsChecked = StartupRegistration.IsEnabled;
            StartWithWindowsCheck.Click += (_, _) => StartupRegistration.Set(StartWithWindowsCheck.IsChecked == true);
            ClientIdBox.Text = controller.Settings.DiscordClientId;
            VersionText.Text = $"CDRP {AppController.Version} · data in {controller.Paths.Root}";

            _trayHideItem = new Forms.ToolStripMenuItem("Hide from Discord", null, (_, _) => TogglePresence());
            var menu = new Forms.ContextMenuStrip();
            menu.Items.Add("Open CDRP", null, (_, _) => ShowFromTray());
            menu.Items.Add(_trayHideItem);
            menu.Items.Add(new Forms.ToolStripSeparator());
            menu.Items.Add("Exit", null, (_, _) => ExitApp());
            _tray = new Forms.NotifyIcon
            {
                Icon = Environment.ProcessPath is { } exe ? System.Drawing.Icon.ExtractAssociatedIcon(exe) : null,
                Text = "CDRP",
                Visible = true,
                ContextMenuStrip = menu,
            };
            _tray.DoubleClick += (_, _) => ShowFromTray();

            controller.StateChanged += Refresh;
            Loaded += (_, _) =>
            {
                RefreshWindows();
                Refresh();
            };
            Refresh();
        }

        public void ShowFromTray()
        {
            Show();
            if (WindowState == WindowState.Minimized)
                WindowState = WindowState.Normal;
            Activate();
        }

        private void Refresh()
        {
            var session = _controller.Session;
            var game = session?.Game;

            if (session is null || game is null)
            {
                GameNameText.Text = "No game detected";
                StatusText.Text = "Open a game and it will show up here.";
                StatusText.Foreground = (Brush)FindResource("Muted");
                SessionPlayedText.Text = SessionPausedText.Text = TotalPlayedText.Text = "–";
                SourceText.Text = "";
                SetCover(null);
            }
            else
            {
                GameNameText.Text = game.Name;
                StatusText.Text = session.IsPlaying ? "● Playing" : "❚❚ Paused (game window not focused)";
                StatusText.Foreground = (Brush)FindResource(session.IsPlaying ? "Green" : "Yellow");
                SessionPlayedText.Text = TimeFormat.Short(session.PlayTime);
                SessionPausedText.Text = TimeFormat.Short(session.PausedTime);
                TotalPlayedText.Text = TimeFormat.Short(_controller.Stats.TotalFor(game.Id));
                var window = _controller.Detection?.Window;
                SourceText.Text = $"Recognised from {SourceName(game.Source)}"
                                  + (window is null ? "" : $" · {window.ProcessName}.exe · \"{window.Title}\"");
                SetCover(_controller.Assets.PreviewUrl(game.ImageKey));
            }

            HidePresenceButton.Content = _controller.PresenceHidden ? "Show on Discord" : "Hide from Discord";
            _trayHideItem.Checked = _controller.PresenceHidden;
            var tip = game is null ? "CDRP – no game" : $"CDRP – {game.Name}";
            _tray.Text = tip.Length > 63 ? tip[..60] + "…" : tip;

            SourcesText.Text =
                $"{_controller.DiscordStatus}\n" +
                $"{_controller.CustomGameCount} games in games.json · {_controller.SteamGameCount} Steam games installed · " +
                $"{_controller.DiscordGameCount:N0} games in Discord's database · VNDB {(_controller.Settings.UseVndb ? "on" : "off")}";
            GamesErrorText.Text = _controller.GamesFileError ?? "";
            GamesErrorText.Visibility = _controller.GamesFileError is null ? Visibility.Collapsed : Visibility.Visible;

            var assets = _controller.Assets.Names.ToList();
            AssetsHint.Text = assets.Count == 0 ? "" : "Uploaded images: " + string.Join(", ", assets);

            StatsList.ItemsSource = _controller.Stats.All().Select(s => new
            {
                s.Value.Name,
                Played = TimeFormat.Short(s.Value.Total),
                s.Value.Sessions,
                LastPlayed = s.Value.LastPlayed == default ? "" : s.Value.LastPlayed.ToLocalTime().ToString("g"),
            }).ToList();
        }

        private static string SourceName(GameSource source) => source switch
        {
            GameSource.Custom => "games.json",
            GameSource.Steam => "your Steam library",
            GameSource.DiscordDatabase => "Discord's game database",
            GameSource.Vndb => "VNDB",
            _ => source.ToString(),
        };

        private void SetCover(string? url)
        {
            if (url == _coverUrl)
                return;
            _coverUrl = url;
            if (url is null)
            {
                CoverImage.Source = Logo;
                return;
            }
            try
            {
                var image = new BitmapImage();
                image.BeginInit();
                image.UriSource = new Uri(url);
                image.DecodePixelWidth = 256;
                image.CacheOption = BitmapCacheOption.OnLoad;
                image.EndInit();
                image.DownloadFailed += (_, _) => CoverImage.Source = Logo;
                CoverImage.Source = image;
            }
            catch (Exception ex) when (ex is UriFormatException or NotSupportedException or IOException)
            {
                CoverImage.Source = Logo;
            }
        }

        // ---- Add game -------------------------------------------------------------

        private void RefreshWindows()
        {
            var ignored = _controller.Settings.IgnoredProcesses.Select(TextUtil.NormalizeProcessName).ToHashSet();
            WindowsList.ItemsSource = _controller.ListWindows()
                .Where(w => !ignored.Contains(TextUtil.NormalizeProcessName(w.ProcessName)))
                .DistinctBy(w => (w.ProcessName, w.Title))
                .OrderBy(w => w.ProcessName, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        private void RefreshWindows_Click(object sender, RoutedEventArgs e) => RefreshWindows();

        private void WindowsList_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (WindowsList.SelectedItem is not WindowSnapshot w)
                return;
            var cleaned = TextUtil.CleanTitle(w.Title);
            NameBox.Text = cleaned;
            ProcessBox.Text = w.ProcessName;
            TitleBox.Text = cleaned;
            UseProcessCheck.IsChecked = true;
            // Generic processes (emulators, engines shared by many games) need the title as well.
            UseTitleCheck.IsChecked = new VisualNovelEngineDetector().IsVisualNovel(w.ProcessName, null)
                                      || w.ProcessName.Contains("onscripter", StringComparison.OrdinalIgnoreCase);
            AddStatusText.Text = "";
        }

        private void AddGame_Click(object sender, RoutedEventArgs e)
        {
            var name = NameBox.Text.Trim();
            var useProcess = UseProcessCheck.IsChecked == true && ProcessBox.Text.Trim().Length > 0;
            var useTitle = UseTitleCheck.IsChecked == true && TitleBox.Text.Trim().Length > 0;
            if (name.Length == 0 || (!useProcess && !useTitle))
            {
                AddStatusText.Foreground = (Brush)FindResource("Yellow");
                AddStatusText.Text = "Give the game a name and match it by process name, window title or both.";
                return;
            }

            var entry = new CustomGameEntry
            {
                Name = name,
                ProcessName = useProcess ? ProcessBox.Text.Trim() : null,
                WindowTitle = useTitle ? TitleBox.Text.Trim() : null,
                Icon = string.IsNullOrWhiteSpace(IconBox.Text) ? null : IconBox.Text.Trim(),
                VndbId = string.IsNullOrWhiteSpace(VndbBox.Text) ? null : VndbBox.Text.Trim(),
            };
            try
            {
                _controller.AddCustomGame(entry);
                AddStatusText.Foreground = (Brush)FindResource("Green");
                AddStatusText.Text = $"Added \"{name}\" to games.json.";
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                AddStatusText.Foreground = (Brush)FindResource("Yellow");
                AddStatusText.Text = "Could not save games.json: " + ex.Message;
            }
        }

        private void OpenGamesFile_Click(object sender, RoutedEventArgs e) => Open(_controller.Paths.Games);

        // ---- Library / settings ---------------------------------------------------

        private async void RefreshDatabase_Click(object sender, RoutedEventArgs e)
        {
            RefreshDbButton.IsEnabled = false;
            try
            {
                await _controller.RefreshDiscordDatabaseAsync();
            }
            finally
            {
                RefreshDbButton.IsEnabled = true;
            }
        }

        private void OpenDataFolder_Click(object sender, RoutedEventArgs e) => Open(_controller.Paths.Root);

        private void ApplyClientId_Click(object sender, RoutedEventArgs e)
        {
            var id = ClientIdBox.Text.Trim();
            if (id.Length > 0 && !id.All(char.IsDigit))
            {
                MessageBox.Show(this, "The application id is a number, found on discord.com/developers/applications.", "CDRP");
                return;
            }
            _controller.Settings.DiscordClientId = id.Length == 0 ? AppSettings.DefaultDiscordClientId : id;
            ClientIdBox.Text = _controller.Settings.DiscordClientId;
            _controller.ApplySettings();
        }

        private void HidePresence_Click(object sender, RoutedEventArgs e) => TogglePresence();

        private void TogglePresence() => _controller.SetPresenceHidden(!_controller.PresenceHidden);

        private static void Open(string path)
        {
            try
            {
                Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
            }
            catch (Exception ex) when (ex is Win32Exception or FileNotFoundException)
            {
                MessageBox.Show(ex.Message, "CDRP");
            }
        }

        // ---- Window / tray lifecycle ----------------------------------------------

        protected override void OnStateChanged(EventArgs e)
        {
            base.OnStateChanged(e);
            if (WindowState == WindowState.Minimized && _controller.Settings.MinimizeToTray)
                Hide();
        }

        protected override void OnClosing(CancelEventArgs e)
        {
            base.OnClosing(e);
            if (_exiting || !_controller.Settings.MinimizeToTray)
            {
                _exiting = true;
                return;
            }
            e.Cancel = true;
            Hide();
            if (!_trayTipShown)
            {
                _trayTipShown = true;
                _tray.ShowBalloonTip(3000, "CDRP is still running", "Right-click the tray icon to exit.", Forms.ToolTipIcon.Info);
            }
        }

        protected override void OnClosed(EventArgs e)
        {
            base.OnClosed(e);
            _tray.Visible = false;
            _tray.Dispose();
            Application.Current.Shutdown();
        }

        private void ExitApp()
        {
            _exiting = true;
            Close();
        }
    }
}
