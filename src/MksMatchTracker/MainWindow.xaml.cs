using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Globalization;
using System.Net.Http;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using MksMatchTracker.Core.Models;
using MksMatchTracker.Core.Services;
using Application = System.Windows.Application;
using Brush = System.Windows.Media.Brush;
using Brushes = System.Windows.Media.Brushes;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;
using MessageBox = System.Windows.MessageBox;
using RadioButton = System.Windows.Controls.RadioButton;

namespace MksMatchTracker;

public enum AppView
{
    Dashboard,
    History,
    Settings
}

public partial class MainWindow : Window
{
    private readonly AppServices _services;
    private readonly ObservableCollection<MatchRowViewModel> _history = new();
    private readonly TrayIconService _tray;

    private OverlayWindow? _overlay;
    private DispatcherTimer? _overlaySyncTimer;
    private bool _exclusiveFullscreenNotified;

    private static readonly HttpClient UpdateHttpClient = new() { Timeout = TimeSpan.FromSeconds(8) };

    private DispatcherTimer? _dashboardNoticeTimer;
    private UpdateCheckResult? _updateResult;
    private bool _updateCheckRunning;
    private AppSettings _settings;
    private AppView _currentView = AppView.Dashboard;
    private bool _initializing = true;
    private bool _loaded;
    private bool _isExiting;
    private WindowState _lastNonMinimizedState = WindowState.Normal;
    private bool _gameRunning;
    private StatsApiConnectionState _apiState = StatsApiConnectionState.Disconnected;

    public MainWindow(AppServices services)
    {
        _services = services;
        InitializeComponent();

        _settings = _services.Settings.Current;
        _opacityTimer.Tick += (_, _) => SaveOpacity();
        _tray = new TrayIconService();
        _tray.OpenRequested += RestoreFromTray;
        _tray.ExitRequested += ExitFromTray;

        HistoryItems.ItemsSource = _history;

        Closing += (_, args) =>
        {
            if (_services.Tracker.PendingCount == 0) return;
            if (!ConfirmDialog.Show(this, "Unsaved matches", "Some matches are waiting for a retry. Closing now will lose these matches. Keep the tracker open to retry automatically.", "Close anyway"))
            {
                _isExiting = false;
                args.Cancel = true;
            }
        };
        _services.Tracker.MatchSkipped += OnSkipped;
        _services.Tracker.MatchRecorded += OnMatchRecorded;
        _services.Tracker.StatusChanged += OnTrackerStatusChanged;
        _services.StatsClient.StateChanged += OnApiStateChanged;
        _services.ProcessWatcher.RunningChanged += OnGameRunningChanged;

        _gameRunning = _services.ProcessWatcher.IsRunning;
        _apiState = _services.StatsClient.State;
        _initializing = false;
    }

    public void ShowView(AppView view)
    {
        bool changed = _currentView != view;
        _currentView = view;
        Nav0.Foreground = GetBrush(view == AppView.Dashboard ? "WinBrush" : "TextSecondaryBrush");
        Nav1.Foreground = GetBrush(view == AppView.History ? "WinBrush" : "TextSecondaryBrush");
        Nav2.Foreground = GetBrush(view == AppView.Settings ? "WinBrush" : "TextSecondaryBrush");
        DashboardView.Visibility = view == AppView.Dashboard ? Visibility.Visible : Visibility.Collapsed;
        HistoryView.Visibility = view == AppView.History ? Visibility.Visible : Visibility.Collapsed;
        SettingsView.Visibility = view == AppView.Settings ? Visibility.Visible : Visibility.Collapsed;

        if (changed) Fade(view == AppView.Dashboard ? DashboardView : view == AppView.Settings ? SettingsView : HistoryView);
        if (view != AppView.Settings)
        {
            SettingsNoticeText.Visibility = Visibility.Collapsed;
        }

        if (view != AppView.Dashboard)
        {
            _dashboardNoticeTimer?.Stop();
            DashboardNoticeText.Visibility = Visibility.Collapsed;
        }

        if (view == AppView.History)
        {
            RefreshHistory();
        }
        else if (view == AppView.Settings)
        {
            RefreshSettingsInfo();
        }
    }

    private void Window_Loaded(object sender, RoutedEventArgs e)
    {
        if (_loaded)
        {
            return;
        }

        _loaded = true;
        _initializing = true;

        SyncStartupSetting();
        ApplyTextSize(_settings.TextSize);
        ApplyWindowSize(_settings.WindowSize, center: _services.AutoStart);
        InitializePersonalization();
        ApplySettingsToControls();

        _initializing = false;

        ShowView(AppView.Dashboard);
        RefreshAll();
        RefreshSettingsInfo();
        UpdateStatus();

        if (_settings.OverlayEnabled)
        {
            ShowOverlay();
        }

        if (_settings.MinimizeToTray)
        {
            _tray.Show();
        }

        _services.Start();
        if (_services.AutoStart) _ = CheckForUpdatesAsync(manual: false);
    }

    private static Version CurrentVersion =>
        typeof(MainWindow).Assembly.GetName().Version ?? new Version(0, 0, 0, 0);

    private async Task CheckForUpdatesAsync(bool manual)
    {
        if (_updateCheckRunning)
        {
            return;
        }

        Version current = CurrentVersion;
        VersionText.Text = $"MKS Match Tracker v{current.Major}.{current.Minor}.{current.Build}";

        if (!UpdateConfig.IsConfigured)
        {
            if (manual)
            {
                UpdateStatusText.Text = "Update check is not configured for this build.";
                UpdateStatusText.Foreground = GetBrush("TextMutedBrush");
            }

            return;
        }

        _updateCheckRunning = true;
        if (manual)
        {
            CheckForUpdatesButton.IsEnabled = false;
            UpdateStatusText.Text = "Checking for updates…";
            UpdateStatusText.Foreground = GetBrush("TextMutedBrush");
        }

        UpdateCheckResult result;
        try
        {
            result = await UpdateChecker.CheckAsync(
                current,
                UpdateConfig.GitHubOwner,
                UpdateConfig.GitHubRepo,
                UpdateHttpClient);
        }
        finally
        {
            _updateCheckRunning = false;
        }

        _updateResult = result;
        AppLog.Write(result.Error is not null
            ? "Update check failed: " + result.Error
            : result.UpdateAvailable
                ? $"Update available: v{result.LatestVersion}"
                : "Update check: up to date.");

        _ = Dispatcher.BeginInvoke(new Action(() => ApplyUpdateResult(result, manual)));
    }

    private void ApplyUpdateResult(UpdateCheckResult result, bool manual)
    {
        CheckForUpdatesButton.IsEnabled = true;

        if (result.UpdateAvailable && result.LatestVersion is not null && result.DownloadUrl is not null)
        {
            string version = $"v{result.LatestVersion.Major}.{result.LatestVersion.Minor}.{result.LatestVersion.Build}";
            DashboardUpdateText.Text = $"Update available: {version}";
            DashboardUpdateBanner.Visibility = Visibility.Visible;
            UpdateStatusText.Text = $"Update available: {version}";
            UpdateStatusText.Foreground = GetBrush("WinBrush");
            DownloadUpdateSettingsButton.Visibility = Visibility.Visible;
            return;
        }

        DashboardUpdateBanner.Visibility = Visibility.Collapsed;
        DownloadUpdateSettingsButton.Visibility = Visibility.Collapsed;

        if (result.Error is not null)
        {
            if (manual)
            {
                UpdateStatusText.Text = "Couldn't check for updates: " + result.Error;
                UpdateStatusText.Foreground = GetBrush("WarningBrush");
            }
        }
        else if (manual)
        {
            UpdateStatusText.Text = "You're on the latest version.";
            UpdateStatusText.Foreground = GetBrush("TextMutedBrush");
        }
    }

    private void CheckForUpdatesButton_Click(object sender, RoutedEventArgs e)
    {
        _ = CheckForUpdatesAsync(manual: true);
    }

    private void DownloadUpdateButton_Click(object sender, RoutedEventArgs e)
    {
        string? url = _updateResult?.DownloadUrl;
        if (!UpdateChecker.IsGitHubUrl(url))
        {
            return;
        }

        try
        {
            Process.Start(new ProcessStartInfo(url!) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            MessageBox.Show(
                this,
                "Could not open the download page: " + ex.Message,
                "MKS Match Tracker",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
        }
    }

    private void Window_Closed(object? sender, EventArgs e)
    {
        _isExiting = true;
        _services.Tracker.MatchSkipped -= OnSkipped;
        _services.Tracker.MatchRecorded -= OnMatchRecorded;
        _services.Tracker.StatusChanged -= OnTrackerStatusChanged;
        _services.StatsClient.StateChanged -= OnApiStateChanged;
        _services.ProcessWatcher.RunningChanged -= OnGameRunningChanged;
        _overlaySyncTimer?.Stop();
        _overlay?.Close();
        _overlay = null;
        SaveOpacity();
        _tray.Dispose();
        _services.Dispose();
    }

    private void Window_StateChanged(object? sender, EventArgs e)
    {
        if (WindowState != WindowState.Minimized)
        {
            _lastNonMinimizedState = WindowState;
        }

        UpdateMaximizeButton();

        if (WindowState == WindowState.Minimized && _settings.MinimizeToTray && !_isExiting)
        {
            HideToTray();
        }
    }

    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape && _currentView != AppView.Dashboard)
        {
            ShowView(AppView.Dashboard);
            e.Handled = true;
        }
    }

    private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount == 2)
        {
            ToggleMaximize();
            e.Handled = true;
            return;
        }

        if (e.ButtonState == MouseButtonState.Pressed)
        {
            try
            {
                DragMove();
            }
            catch (InvalidOperationException)
            {
                // The mouse button was released before the drag started.
            }
        }
    }

    private void SettingsButton_Click(object sender, RoutedEventArgs e)
    {
        ShowView(AppView.Settings);
    }

    private void HistoryButton_Click(object sender, RoutedEventArgs e)
    {
        ShowView(AppView.History);
    }

    private void BackButton_Click(object sender, RoutedEventArgs e)
    {
        ShowView(AppView.Dashboard);
    }

    private void MinimizeButton_Click(object sender, RoutedEventArgs e)
    {
        WindowState = WindowState.Minimized;
    }

    private void MaximizeButton_Click(object sender, RoutedEventArgs e)
    {
        ToggleMaximize();
    }

    private void CloseButton_Click(object sender, RoutedEventArgs e)
    {
        _isExiting = true;
        Close();
    }

    private void ToggleMaximize()
    {
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
    }

    private void UpdateMaximizeButton()
    {
        bool maximized = WindowState == WindowState.Maximized;
        MaximizeButton.Content = maximized ? "\uE923" : "\uE922";
        MaximizeButton.ToolTip = maximized ? "Restore" : "Maximize";
    }

    private void HideToTray()
    {
        Hide();
        _tray.Show();
    }

    private void RestoreFromTray()
    {
        if (_isExiting)
        {
            return;
        }

        Show();
        WindowState = _lastNonMinimizedState == WindowState.Maximized
            ? WindowState.Maximized
            : WindowState.Normal;
        Activate();
        Topmost = true;
        Topmost = false;
        Focus();
    }

    private void ExitFromTray()
    {
        _isExiting = true;
        Close();
    }

    private void TextSizeRadio_Checked(object sender, RoutedEventArgs e)
    {
        if (_initializing || sender is not RadioButton { Tag: string tag } ||
            !Enum.TryParse(tag, out TextSizeOption option))
        {
            return;
        }

        _settings.TextSize = option;
        ApplyTextSize(option);
        _services.Settings.Update(settings => settings.TextSize = option);
    }

    private void WindowSizeRadio_Checked(object sender, RoutedEventArgs e)
    {
        if (_initializing || sender is not RadioButton { Tag: string tag } ||
            !Enum.TryParse(tag, out WindowSizeOption option))
        {
            return;
        }

        _settings.WindowSize = option;
        ApplyWindowSize(option, center: false);
        _services.Settings.Update(settings => settings.WindowSize = option);
    }

    private void StartWithWindowsToggle_Click(object sender, RoutedEventArgs e)
    {
        if (_initializing)
        {
            return;
        }

        bool enabled = StartWithWindowsToggle.IsChecked == true;
        if (!_services.Startup.SetEnabled(enabled))
        {
            StartWithWindowsToggle.IsChecked = !enabled;
            MessageBox.Show(
                this,
                "Could not update the Windows startup setting.",
                "MKS Match Tracker",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
            return;
        }

        _settings.StartWithWindows = enabled;
        _services.Settings.Update(settings => settings.StartWithWindows = enabled);
        ShowSettingsNotice(enabled ? "Start with Windows enabled." : "Start with Windows disabled.");
    }

    private void MinimizeToTrayToggle_Click(object sender, RoutedEventArgs e)
    {
        if (_initializing)
        {
            return;
        }

        bool enabled = MinimizeToTrayToggle.IsChecked == true;
        _settings.MinimizeToTray = enabled;
        _services.Settings.Update(settings => settings.MinimizeToTray = enabled);

        if (enabled)
        {
            _tray.Show();
        }
        else
        {
            _tray.Hide();
        }

        ShowSettingsNotice(enabled ? "Minimize to system tray enabled." : "Minimize to system tray disabled.");
    }

    private void OverlayToggle_Click(object sender, RoutedEventArgs e)
    {
        if (_initializing)
        {
            return;
        }

        bool enabled = OverlayToggle.IsChecked == true;
        _settings.OverlayEnabled = enabled;
        _services.Settings.Update(settings => settings.OverlayEnabled = enabled);

        if (enabled)
        {
            ShowOverlay();
        }
        else
        {
            HideOverlay();
        }

        UpdatePreview();
        ShowSettingsNotice(enabled
            ? "Mini overlay enabled. It appears over Rocket League while the game is in the foreground."
            : "Mini overlay disabled.");
    }

    private readonly DispatcherTimer _opacityTimer = new() { Interval = TimeSpan.FromMilliseconds(250) };

    private void SaveOpacity()
    {
        if (!_opacityTimer.IsEnabled) return;
        _opacityTimer.Stop();
        _services.Settings.Update(settings => settings.OverlayOpacity = _settings.OverlayOpacity);
    }

    private void OverlayOpacitySlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_initializing)
        {
            return;
        }

        double opacity = Math.Clamp(
            OverlayOpacitySlider.Value / 100.0,
            AppSettings.MinOverlayOpacity,
            AppSettings.MaxOverlayOpacity);
        OverlayOpacityValueText.Text = FormatOpacity(opacity);
        _settings.OverlayOpacity = opacity;
        _opacityTimer.Stop();
        _opacityTimer.Start();
        _overlay?.SetOpacity(opacity);
        PreviewStrip.Opacity = opacity;
    }

    private void ResetOverlayPositionButton_Click(object sender, RoutedEventArgs e)
    {
        if (_overlay is not null)
        {
            _overlay.ResetPosition();
        }
        else
        {
            _services.Settings.Update(settings =>
            {
                settings.OverlayLeft = null;
                settings.OverlayTop = null;
            });
        }

        ShowSettingsNotice("Overlay position reset.");
    }

    private void OverlaySizeSmall_Click(object sender, RoutedEventArgs e)
    {
        ApplyOverlayPreset(AppSettings.OverlaySmallWidth, AppSettings.OverlaySmallHeight);
    }

    private void OverlaySizeMedium_Click(object sender, RoutedEventArgs e)
    {
        ApplyOverlayPreset(AppSettings.OverlayMediumWidth, AppSettings.OverlayMediumHeight);
    }

    private void OverlaySizeLarge_Click(object sender, RoutedEventArgs e)
    {
        ApplyOverlayPreset(AppSettings.OverlayLargeWidth, AppSettings.OverlayLargeHeight);
    }

    private void ApplyOverlayPreset(double width, double height)
    {
        if (_overlay != null)
        {
            _overlay.SetSize(width, height);
            return;
        }
        _settings.OverlayWidth = width;
        _settings.OverlayHeight = height;
        _services.Settings.Update(settings =>
        {
            settings.OverlayWidth = width;
            settings.OverlayHeight = height;
        });
        UpdatePreview();

    }

    private void ShowOverlay()
    {
        if (_overlay is null)
        {
            _overlay = new OverlayWindow(_services.Settings);
            _overlay.BoundsSaved += UpdatePreview;
        }

        _overlay.UpdateStats(_displayStats);
        StartOverlaySync();
    }

    private void HideOverlay()
    {
        _overlaySyncTimer?.Stop();
        _overlay?.Hide();
    }

    private void StartOverlaySync()
    {
        if (_overlaySyncTimer is null)
        {
            _overlaySyncTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) };
            _overlaySyncTimer.Tick += (_, _) => SyncOverlayToGame();
        }

        _overlaySyncTimer.Start();
        SyncOverlayToGame();
    }

    /// <summary>
    /// Shows the overlay only while Rocket League is open and in the foreground, and keeps it inside the
    /// game window. Plain window queries only; the game itself is never touched.
    /// </summary>
    private void SyncOverlayToGame()
    {
        if (_overlay is null || !_settings.OverlayEnabled)
        {
            return;
        }

        if (!_gameRunning || !RocketLeagueWindow.TryGetBounds(out Int32Rect gameBoundsPx, out IntPtr gameHandle))
        {
            _overlay.Hide();
            _exclusiveFullscreenNotified = false;
            return;
        }

        IntPtr mksHandle = new WindowInteropHelper(this).Handle;
        if (!RocketLeagueWindow.IsForeground(gameHandle, mksHandle))
        {
            _overlay.Hide();
            _exclusiveFullscreenNotified = false;
            return;
        }

        if (RocketLeagueWindow.IsExclusiveFullscreen())
        {
            _overlay.Hide();
            if (!_exclusiveFullscreenNotified)
            {
                _exclusiveFullscreenNotified = true;
                NotifyOverlayExclusiveFullscreen();
            }

            return;
        }

        _exclusiveFullscreenNotified = false;

        double scale = RocketLeagueWindow.GetDpiScale(gameHandle);
        var gameBounds = new Rect(
            gameBoundsPx.X / scale,
            gameBoundsPx.Y / scale,
            gameBoundsPx.Width / scale,
            gameBoundsPx.Height / scale);
        _overlay.ShowWithin(gameBounds);
    }

    private void NotifyOverlayExclusiveFullscreen()
    {
        const string message =
            "Rocket League is in exclusive fullscreen, so the overlay cannot be drawn over it. " +
            "Switch to Borderless (Settings → Video → Window Mode); it fills the screen the same way and lets the overlay show.";
        AppLog.Write("Overlay: " + message);
        ShowDashboardNotice(message);
        ShowSettingsNotice(message);
    }

    private static string FormatOpacity(double opacity)
    {
        return Math.Round(opacity * 100).ToString(CultureInfo.InvariantCulture) + "%";
    }

    private void ForgetPlayer_Click(object sender, RoutedEventArgs e)
    {
        if (!ConfirmDialog.Show(this, "Forget tracked player?", "The next eligible match will identify the player again. Match history is preserved.", "Forget player")) return;
        _services.Tracker.ForgetPlayer();
        ShowSettingsNotice("Player identity cleared.");
    }

    private bool WaitingForSave()
    {
        if (_services.Tracker.PendingCount == 0) return false;
        MessageBox.Show(this, "Wait for pending matches to save before clearing or resetting.", "MKS Match Tracker");
        return true;
    }

    private void ClearHistoryButton_Click(object sender, RoutedEventArgs e)
    {
        bool confirmed = ConfirmDialog.Show(
            this,
            "Clear match history?",
            "This permanently deletes all recorded matches and resets wins, losses, win rate and streaks to zero. This cannot be undone.",
            "Clear history");
        if (!confirmed)
        {
            return;
        }

        try
        {
            if (WaitingForSave()) return;
            int deleted = _services.Repository.ClearHistory();
            RefreshAll();
            ShowSettingsNotice(deleted == 0 ? "Match history was already empty." : "Match history cleared.");
        }
        catch (Exception ex)
        {
            MessageBox.Show(
                this,
                "Could not clear match history: " + ex.Message,
                "MKS Match Tracker",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
        }
    }

    private void ResetStatsButton_Click(object sender, RoutedEventArgs e)
    {
        string? message = ConfirmAndResetStatistics();
        if (message is not null)
        {
            if (_currentView == AppView.Dashboard) ShowDashboardNotice(message);
            else ShowSettingsNotice(message);
        }
    }

    private string? ConfirmAndResetStatistics()
    {
        bool confirmed = ConfirmDialog.Show(
            this,
            "Reset all statistics?",
            "This resets wins, losses, win rate and streaks for all playlists and periods, including those outside the current filters. Your match history stays visible, but existing matches will no longer count toward statistics. This cannot be undone.",
            "Reset statistics");
        if (!confirmed)
        {
            return null;
        }

        try
        {
            if (WaitingForSave()) return null;
            int updated = _services.Repository.ResetStatistics();
            RefreshAll();
            return updated == 0
                ? "Statistics were already at zero."
                : "Statistics reset. Existing matches are now excluded.";
        }
        catch (Exception ex)
        {
            MessageBox.Show(
                this,
                "Could not reset statistics: " + ex.Message,
                "MKS Match Tracker",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
            return null;
        }
    }

    private void SyncStartupSetting()
    {
        if (!_services.AutoStart)
        {
            return;
        }

        bool actual = _services.Startup.IsEnabled();
        if (_settings.StartWithWindows == actual)
        {
            return;
        }

        _settings.StartWithWindows = actual;
        _services.Settings.Update(settings => settings.StartWithWindows = actual);
    }

    private void ApplySettingsToControls()
    {
        if (_settings.TextSize == TextSizeOption.Small)
        {
            TextSmallRadio.IsChecked = true;
        }
        else if (_settings.TextSize == TextSizeOption.Large)
        {
            TextLargeRadio.IsChecked = true;
        }
        else
        {
            TextNormalRadio.IsChecked = true;
        }

        if (_settings.WindowSize == WindowSizeOption.Compact)
        {
            WindowCompactRadio.IsChecked = true;
        }
        else if (_settings.WindowSize == WindowSizeOption.Large)
        {
            WindowLargeRadio.IsChecked = true;
        }
        else
        {
            WindowDefaultRadio.IsChecked = true;
        }

        StartWithWindowsToggle.IsChecked = _settings.StartWithWindows;
        MinimizeToTrayToggle.IsChecked = _settings.MinimizeToTray;

        LockOverlay.IsChecked = _settings.OverlayLocked;
        LayoutButton.Content = $"Layout: {_settings.OverlayLayout}  ▾";
        OverlayToggle.IsChecked = _settings.OverlayEnabled;
        OverlayOpacitySlider.Value = Math.Round(_settings.OverlayOpacity * 100);
        OverlayOpacityValueText.Text = FormatOpacity(_settings.OverlayOpacity);
        UpdatePreview();
    }

    private static void ApplyTextSize(TextSizeOption option)
    {
        double baseSize;
        double small;
        double label;
        double heroStat;
        double stat;
        double statSecondary;
        double viewTitle;
        double title;
        double dialogTitle;

        switch (option)
        {
            case TextSizeOption.Small:
                baseSize = 12;
                small = 10;
                label = 10;
                heroStat = 38;
                stat = 26;
                statSecondary = 22;
                viewTitle = 20;
                title = 12.5;
                dialogTitle = 15;
                break;
            case TextSizeOption.Large:
                baseSize = 15;
                small = 12.5;
                label = 12;
                heroStat = 52;
                stat = 36;
                statSecondary = 30;
                viewTitle = 26;
                title = 14;
                dialogTitle = 18;
                break;
            default:
                baseSize = 13;
                small = 11;
                label = 10.5;
                heroStat = 44;
                stat = 30;
                statSecondary = 26;
                viewTitle = 22;
                title = 13;
                dialogTitle = 16;
                break;
        }

        ResourceDictionary resources = Application.Current.Resources;
        resources["BaseFontSize"] = baseSize;
        resources["SmallFontSize"] = small;
        resources["LabelFontSize"] = label;
        resources["HeroStatFontSize"] = heroStat;
        resources["StatFontSize"] = stat;
        resources["StatSecondaryFontSize"] = statSecondary;
        resources["ViewTitleFontSize"] = viewTitle;
        resources["TitleFontSize"] = title;
        resources["DialogTitleFontSize"] = dialogTitle;
    }

    private void ApplyWindowSize(WindowSizeOption option, bool center)
    {
        (double width, double height) = option switch
        {
            WindowSizeOption.Compact => (480d, 570d),
            WindowSizeOption.Large => (880d, 760d),
            _ => (700d, 650d)
        };

        if (WindowState == WindowState.Maximized)
        {
            WindowState = WindowState.Normal;
        }

        Rect workArea = SystemParameters.WorkArea;
        Width = Math.Min(width, Math.Max(MinWidth, workArea.Width));
        Height = Math.Min(height, Math.Max(MinHeight, workArea.Height));

        if (center)
        {
            Left = workArea.Left + (workArea.Width - Width) / 2;
            Top = workArea.Top + (workArea.Height - Height) / 2;
        }
        else
        {
            ClampToWorkArea();
        }
    }

    private void ClampToWorkArea()
    {
        Rect workArea = SystemParameters.WorkArea;
        if (double.IsNaN(Left) || double.IsNaN(Top))
        {
            Left = workArea.Left + (workArea.Width - Width) / 2;
            Top = workArea.Top + (workArea.Height - Height) / 2;
            return;
        }

        Left = Math.Max(workArea.Left, Math.Min(Left, workArea.Right - Width));
        Top = Math.Max(workArea.Top, Math.Min(Top, workArea.Bottom - Height));
    }

    private DateTime _sessionStart = DateTime.UtcNow;
    private string _period = "Since reset";
    private string? _playlist;
    private DashboardStats _displayStats = DashboardStats.Empty;
    private IReadOnlyList<MatchRecord> _matches = Array.Empty<MatchRecord>();

    private void RefreshAll()
    {
        _matches = _services.Repository.GetMatches();
        UpdateDashboard();
        if (_currentView == AppView.History) RefreshHistory();
    }

    private void RefreshHistory() => UpdateHistory(_matches);

    private void OnSkipped(string reason)
    {
        if (!reason.StartsWith("Match skipped") && !reason.StartsWith("Match could")) return;
        Dispatcher.BeginInvoke(new Action(() =>
        {
            TrackingWarning.Text = reason;
            TrackingWarning.Visibility = Visibility.Visible;
        }));
    }

    private void Choose(System.Windows.Controls.Button button, IEnumerable<string> options, Action<string> select)
    {
        var menu = new ContextMenu { PlacementTarget = button, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom };
        foreach (string option in options)
        {
            var item = new MenuItem { Header = option };
            item.Click += (_, _) => select(option);
            menu.Items.Add(item);
        }
        menu.IsOpen = true;
    }

    private void Period_Click(object sender, RoutedEventArgs e) =>
        Choose(PeriodButton, new[] { "Since reset", "Current session", "Today" }, value =>
        {
            _period = value;
            UpdateDashboard();
        });

    private void Playlist_Click(object sender, RoutedEventArgs e) =>
        Choose(PlaylistButton, _matches.Where(m => m.IsCounted).Select(m => m.PlaylistName)
            .Distinct().OrderBy(n => n).Prepend("All playlists"), value =>
        {
            _playlist = value == "All playlists" ? null : value;
            UpdateDashboard();
        });

    private void LockOverlay_Click(object sender, RoutedEventArgs e)
    {
        _settings.OverlayLocked = LockOverlay.IsChecked == true;
        _services.Settings.Update(x => x.OverlayLocked = _settings.OverlayLocked);
        _overlay?.ApplyLock();
    }

    private void Layout_Click(object sender, RoutedEventArgs e) =>
        Choose(LayoutButton, Enum.GetNames<OverlayLayout>(), value =>
        {
            _settings.OverlayLayout = Enum.Parse<OverlayLayout>(value);
            _services.Settings.Update(x => x.OverlayLayout = _settings.OverlayLayout);
            LayoutButton.Content = $"Layout: {value}  ▾";
            _overlay?.ApplyLayout();
            UpdatePreview();
        });

    private static Geometry Gauge(double fraction)
    {
        if (fraction <= 0) return Geometry.Empty;
        const double start = 135;
        double angle = (start + 270 * fraction) * Math.PI / 180;
        var arc = new StreamGeometry();
        using (var ctx = arc.Open())
        {
            double offset = 94 / Math.Sqrt(2);
            ctx.BeginFigure(new System.Windows.Point(103 - offset, 103 + offset), false, false);
            ctx.ArcTo(new System.Windows.Point(103 + 94 * Math.Cos(angle), 103 + 94 * Math.Sin(angle)),
                new System.Windows.Size(94, 94), 0, fraction > 2.0 / 3, SweepDirection.Clockwise, true, false);
        }
        arc.Freeze();
        return arc;
    }

    private void UpdateDashboard()
    {
        if (!_matches.Any(m => m.IsCounted && m.PlaylistName == _playlist)) _playlist = null;
        PeriodButton.Content = _period + "   ▾";
        PlaylistButton.Content = (_playlist ?? "All playlists") + "   ▾";
        DateTime from = _period switch
        {
            "Current session" => _sessionStart,
            "Today" => DateTime.Today.ToUniversalTime(),
            _ => DateTime.MinValue
        };
        var rows = _matches.Where(m => m.IsCounted && m.PlayedAtUtc >= from &&
            (_playlist == null || m.PlaylistName == _playlist)).ToList();
        var stats = StatsCalculator.Compute(rows.Select(m => m.Outcome).Reverse().ToArray());
        bool changed = _displayStats != stats;
        _displayStats = stats;
        QuickReset.IsEnabled = _matches.Any(m => m.IsCounted);
        _overlay?.UpdateStats(stats, changed);
        UpdatePreview();
        if (changed && DashboardView.IsVisible)
        {
            Fade(WinsValue);
            Fade(LossesValue);
            Fade(FormStrip);
        }
        Ring.Data = Gauge(1);
        Ring.Stroke = GetBrush(rows.Count == 0 ? "BorderBrush" : "LossBrush");
        PaintGauge(stats.WinRate / 100);
        WinRateValue.Text = rows.Count == 0 ? "—" : stats.WinRate.ToString("0.#", CultureInfo.InvariantCulture) + "%";
        MatchCount.Text = rows.Count == 1 ? "1 MATCH" : $"{rows.Count} MATCHES";
        PaintCount(WinsValue, stats.Wins);
        PaintCount(LossesValue, stats.Losses);
        int n = stats.CurrentStreakLength;
        bool win = stats.CurrentStreakOutcome == MatchOutcome.Win;
        CurrentStreakValue.Text = n == 0 ? "—" : win ? $"↑ {n} {(n == 1 ? "win" : "wins")}" : $"↓ {n} {(n == 1 ? "loss" : "losses")}";
        CurrentStreakValue.Foreground = GetBrush(n == 0 ? "TextMutedBrush" : win ? "WinBrush" : "LossBrush");
        HighestStreakValue.Text = stats.HighestWinStreak == 1 ? "1 win" : $"{stats.HighestWinStreak} wins";
        FormStrip.Children.Clear();
        foreach (var m in rows.Take(10).Reverse())
        {
            bool won = m.Outcome == MatchOutcome.Win;
            FormStrip.Children.Add(new Border
            {
                Background = GetBrush(won ? "WinTintBrush" : "LossTintBrush"),
                CornerRadius = new CornerRadius(5), Margin = new Thickness(2), Padding = new Thickness(0,4,0,4),
                ToolTip = $"{m.PlaylistName}  {MatchRowViewModel.FormatScore(m)}",
                Child = new TextBlock { Text = won ? "W" : "L", FontWeight = FontWeights.Bold,
                    TextAlignment = TextAlignment.Center, Foreground = GetBrush(won ? "WinBrush" : "LossBrush") }
            });
        }
        Recent.ItemsSource = rows.Take(3).Select(m => new MatchRowViewModel(m)).ToArray();
        EmptyText.Visibility = rows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void UpdateHistory(IReadOnlyList<MatchRecord> matches)
    {
        _history.Clear();
        foreach (MatchRecord match in matches)
        {
            _history.Add(new MatchRowViewModel(match));
        }

        int excluded = matches.Count(match => !match.IsCounted);
        string countText = matches.Count == 1 ? "1 match" : $"{matches.Count} matches";
        if (excluded > 0)
        {
            countText += excluded == 1 ? " · 1 excluded" : $" · {excluded} excluded";
        }

        HistoryCountText.Text = countText;
        HistoryEmptyState.Visibility = matches.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        HistoryItems.Visibility = matches.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
    }

    private void RefreshSettingsInfo()
    {
        StatsApiConfig config = _services.StatsConfig;
        if (!config.Found)
        {
            StatsApiConfigText.Text =
                "Stats API: not configured. Create TAStatsAPI.ini with PacketSendRate above 0, then restart Rocket League.";
            StatsApiConfigText.Foreground = GetBrush("WarningBrush");
        }
        else if (!config.Enabled && config.Error != null)
        {
            StatsApiConfigText.Text = config.Error;
            StatsApiConfigText.Foreground = GetBrush("WarningBrush");
        }
        else if (!config.Enabled)
        {
            StatsApiConfigText.Text =
                $"Stats API: disabled in {System.IO.Path.GetFileName(config.ConfigPath)}. Set PacketSendRate above 0, then restart Rocket League.";
            StatsApiConfigText.Foreground = GetBrush("WarningBrush");
        }
        else
        {
            StatsApiConfigText.Text =
                $"Stats API: enabled on port {config.Port} (PacketSendRate {config.PacketSendRate.ToString(CultureInfo.InvariantCulture)}).";
            StatsApiConfigText.Foreground = GetBrush("TextMutedBrush");
        }

        StatsApiConfigPathText.Text = $"Config: {config.ConfigPath}";
        DataPathText.Text = $"Database: {_services.Paths.DatabasePath}";

        Visibility enableVisibility = config.Enabled ? Visibility.Collapsed : Visibility.Visible;
        EnableStatsApiButton.Visibility = enableVisibility;
        DashboardApiHint.Visibility = enableVisibility;
    }

    private void EnableStatsApiButton_Click(object sender, RoutedEventArgs e)
    {
        StatsApiConfig config = _services.StatsConfig;
        bool confirmed = ConfirmDialog.Show(
            this,
            "Enable the Stats API?",
            $"MKS Match Tracker will set PacketSendRate=1 in:\n{config.ConfigPath}\n\nRocket League must be restarted afterwards for the change to take effect.",
            "Enable");
        if (!confirmed)
        {
            return;
        }

        string message;
        try
        {
            StatsApiConfig updated = StatsApiConfigurator.Enable(config.ConfigPath);
            _services.ReloadStatsConfig();
            RefreshSettingsInfo();
            UpdateStatus();

            if (!updated.Enabled)
            {
                message = "The Stats API could not be enabled. Check the configuration file and try again.";
            }
            else if (updated.Port != _services.StatsClient.Port)
            {
                message = $"Stats API enabled on port {updated.Port}. Restart Rocket League and MKS Match Tracker to connect.";
            }
            else
            {
                message = "Stats API enabled. Restart Rocket League to connect.";
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show(
                this,
                "Could not update the Stats API config: " + ex.Message,
                "MKS Match Tracker",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
            return;
        }

        if (_currentView == AppView.Settings)
        {
            ShowSettingsNotice(message);
        }
        else
        {
            ShowDashboardNotice(message);
        }
    }

    private void UpdateStatus()
    {
        TrackerStatus status = _services.Tracker.Status;
        string statusText;
        Brush statusBrush;

        if (status.IsReplaySession)
        {
            statusText = "Replay playback · Not tracked";
            statusBrush = GetBrush("TextMutedBrush");
        }
        else if (status.IsMatchActive)
        {
            if (_apiState != StatsApiConnectionState.Connected)
            {
                statusText = "Match in progress · Disconnected";
                statusBrush = GetBrush("WarningBrush");
            }
            else
            {
                statusText = "Match in progress";
                if (!string.IsNullOrWhiteSpace(status.PlaylistName) && status.PlaylistName != "Unknown")
                {
                    statusText += " · " + status.PlaylistName;
                }

                if (status.LocalScore.HasValue && status.OpponentScore.HasValue)
                {
                    statusText += $" · {status.LocalScore.Value}–{status.OpponentScore.Value}";
                }

                statusBrush = GetBrush("WinBrush");
            }
        }
        else if (!_gameRunning)
        {
            statusText = "Rocket League not running";
            statusBrush = GetBrush("TextMutedBrush");
        }
        else if (!_services.StatsConfig.Enabled)
        {
            statusText = "Rocket League running · Check API settings";
            statusBrush = GetBrush("WarningBrush");
        }
        else if (_services.StatsConfig.Port != _services.StatsClient.Port)
        {
            statusText = "API port changed · Restart tracker";
            statusBrush = GetBrush("WarningBrush");
        }
        else if (_apiState != StatsApiConnectionState.Connected)
        {
            statusText = "Rocket League running · Establishing connection…";
            statusBrush = GetBrush("WarningBrush");
        }
        else
        {
            statusText = "Rocket League running";
            statusBrush = GetBrush("WinBrush");
        }

        StatusText.Text = statusText;
        StatusDot.Fill = statusBrush;

        string apiText;
        Brush apiBrush;
        if (_apiState == StatsApiConnectionState.Connected)
        {
            apiText = "Connected";
            apiBrush = GetBrush("WinBrush");
        }
        else if (!_services.StatsConfig.Enabled)
        {
            apiText = "Disabled";
            apiBrush = GetBrush("WarningBrush");
        }
        else if (_gameRunning)
        {
            apiText = "Connecting…";
            apiBrush = GetBrush("WarningBrush");
        }
        else
        {
            apiText = "Disconnected";
            apiBrush = GetBrush("TextMutedBrush");
        }

        ApiStatusText.Text = apiText;
        ApiStatusText.Foreground = apiBrush;

    }

    private void ShowSettingsNotice(string message)
    {
        SettingsNoticeText.Text = message;
        SettingsNoticeText.Foreground = GetBrush("WinBrush");
        SettingsNoticeText.Visibility = Visibility.Visible;
    }

    private void ShowDashboardNotice(string message)
    {
        DashboardNoticeText.Text = message;
        DashboardNoticeText.Visibility = Visibility.Visible;

        if (_dashboardNoticeTimer is null)
        {
            var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(4) };
            timer.Tick += (_, _) =>
            {
                timer.Stop();
                DashboardNoticeText.Visibility = Visibility.Collapsed;
            };
            _dashboardNoticeTimer = timer;
        }

        _dashboardNoticeTimer.Stop();
        _dashboardNoticeTimer.Start();
    }

    private Brush GetBrush(string key)
    {
        return TryFindResource(key) as Brush ?? Brushes.Transparent;
    }

    private void OnMatchRecorded(MatchRecord record)
    {
        Dispatcher.BeginInvoke(new Action(() =>
        {
            if (_services.Tracker.PendingCount == 0) TrackingWarning.Visibility = Visibility.Collapsed;
            RefreshAll();
            if (record.PlayedAtUtc >= (_period == "Current session" ? _sessionStart : DateTime.MinValue)
                && (_playlist is null || record.PlaylistName == _playlist))
                SlideLatestResult();
        }));
    }

    private void OnTrackerStatusChanged(TrackerStatus status)
    {
        Dispatcher.BeginInvoke(new Action(UpdateStatus));
    }

    private void OnApiStateChanged(StatsApiConnectionState state)
    {
        _apiState = state;
        Dispatcher.BeginInvoke(new Action(UpdateStatus));
    }

    private void OnGameRunningChanged(bool running)
    {
        var changedAt = DateTime.UtcNow;
        Dispatcher.BeginInvoke(new Action(() =>
        {
            _gameRunning = running;
            if (running) _sessionStart = changedAt;
            UpdateStatus();
            if (running)
            {
                RefreshSettingsInfo();
                UpdateDashboard();
            }
            SyncOverlayToGame();
        }));
    }
}
