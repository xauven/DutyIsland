using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using DutyIsland.Services;
using DutyIsland.ViewModels;
using DutyIsland.Views;

namespace DutyIsland;

public partial class App : Application
{
    private static ConfigService? _configService;
    private static DutyService? _dutyService;
    private static WeatherService? _weatherService;
    private static IslandWindow? _islandWindow;
    private static TrayIcon? _trayIcon;
    private static SettingsWindow? _settingsWindow;
    private static DetailWindow? _detailWindow;
    private static ReminderWindow? _reminderWindow;
    private static DispatcherTimer? _reminderTimer;
    private static DispatcherTimer? _weatherTimer;
    private static DispatcherTimer? _syncTimer;
    private static DispatcherTimer? _syncDebounceTimer;
    private static SyncService? _syncService;
    private static string _lastReminderDate = string.Empty;
    private static bool _updateChecking;

    public static SyncService? Sync => _syncService;

    private static readonly object SettingsLock = new();
    private static readonly object DetailLock = new();

    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            _configService = new ConfigService();
            _configService.Load();
            _dutyService = new DutyService(_configService);
            _weatherService = new WeatherService();
            _weatherService.LoadCache();
            _syncService = new SyncService(_configService);

            var args = desktop.Args ?? Array.Empty<string>();
            bool debugMode = args.Contains("--settings") || args.Contains("--reminder") || args.Contains("--update");

            _islandWindow = new IslandWindow(_configService, _dutyService, _weatherService);
            _islandWindow.Show();

            if (!_configService.Config.SetupCompleted && !debugMode)
                ShowWelcome();

            SetupTray(desktop);
            SetupWeather();
            SetupReminder();
            SetupSync();

            if (args.Contains("--settings")) OpenSettings();
            if (args.Contains("--reminder")) ShowReminder();
            if (args.Contains("--update")) _ = ForceUpdateAsync();

            if (_configService.Config.SetupCompleted && !debugMode)
                _ = AutoCheckUpdateAsync();

            desktop.Exit += (_, _) => Cleanup();
        }

        base.OnFrameworkInitializationCompleted();
    }

    private static void Cleanup()
    {
        _syncTimer?.Stop();
        _syncDebounceTimer?.Stop();
        _trayIcon?.Dispose();
        _trayIcon = null;
    }

    private void SetupTray(IClassicDesktopStyleApplicationLifetime desktop)
    {
        _trayIcon = new TrayIcon
        {
            Icon = IconLoader.LoadTrayIcon(),
            ToolTipText = "班级值日 · DutyIsland"
        };

        var menu = new NativeMenu();
        menu.Add(new NativeMenuItem("今日值日") { Command = new RelayCommand(OpenDetail) });
        menu.Add(new NativeMenuItem("显示/隐藏灵动岛") { Command = new RelayCommand(ToggleIsland) });
        menu.Add(new NativeMenuItem("立即提醒") { Command = new RelayCommand(ShowReminder) });
        menu.Add(new NativeMenuItem("检查更新") { Command = new RelayCommand(() => _ = CheckForUpdatesAsync(true)) });
        menu.Add(new NativeMenuItem("云同步...") { Command = new RelayCommand(() => OpenSettings(syncPage: true)) });
        menu.Add(new NativeMenuItem("设置...") { Command = new RelayCommand(() => OpenSettings()) });
        menu.Add(new NativeMenuItemSeparator());
        menu.Add(new NativeMenuItem("退出") { Command = new RelayCommand(() => desktop.Shutdown()) });
        _trayIcon.Menu = menu;
    }

    private static void SetupWeather()
    {
        _ = RefreshWeather();
        _weatherTimer = new DispatcherTimer { Interval = TimeSpan.FromMinutes(30) };
        _weatherTimer.Tick += (_, _) => _ = RefreshWeather();
        _weatherTimer.Start();
    }

    private static async Task RefreshWeather()
    {
        if (_configService == null || _weatherService == null) return;
        var cfg = _configService.Config;
        var city = cfg.WeatherAutoLocate ? null : cfg.WeatherCity;
        await _weatherService.RefreshAsync(city, cfg.WeatherAutoLocate);
    }

    /// <summary>
    /// 云同步：已登录时每 10 秒轮询一次；本机配置变化后 2 秒防抖上传。
    /// </summary>
    private static void SetupSync()
    {
        if (_syncService == null || _configService == null) return;

        if (_syncService.IsLoggedIn)
            _ = _syncService.PollOnceAsync();

        _syncTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(10) };
        _syncTimer.Tick += (_, _) => _ = _syncService.PollOnceAsync();
        _syncTimer.Start();

        _syncDebounceTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        _syncDebounceTimer.Tick += (_, _) =>
        {
            _syncDebounceTimer!.Stop();
            if (_syncService.IsLoggedIn) _ = _syncService.PushAsync();
        };
        _configService.ConfigChanged += () =>
        {
            if (_syncService.IsLoggedIn)
            {
                _syncDebounceTimer.Stop();
                _syncDebounceTimer.Start();
            }
        };
    }

    private static void SetupReminder()
    {
        _reminderTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(30) };
        _reminderTimer.Tick += (_, _) =>
        {
            var cfg = _configService?.Config;
            if (cfg == null || !cfg.ReminderEnabled) return;

            var now = DateTime.Now;
            var todayKey = now.ToString("yyyy-MM-dd");
            if (_lastReminderDate == todayKey) return;

            if (TimeSpan.TryParse(cfg.ReminderTime, out var reminderTime))
            {
                var diff = now.TimeOfDay - reminderTime;
                if (diff.TotalMinutes >= 0 && diff.TotalMinutes < 2)
                {
                    _lastReminderDate = todayKey;
                    ShowReminder();
                }
            }
        };
        _reminderTimer.Start();
    }

    public static void ShowReminder()
    {
        if (_configService == null || _dutyService == null) return;
        if (_reminderWindow != null)
        {
            _reminderWindow.Activate();
            return;
        }
        var cfg = _configService.Config;
        var duty = _dutyService.GetDuty(DateTime.Today);
        var tasks = cfg.Tasks.Select(t => $"{t.Icon} {t.Name}").ToList();
        var reminder = new ReminderWindow(duty, tasks, cfg.ReminderDuration);
        _reminderWindow = reminder;
        reminder.Closed += (_, _) => _reminderWindow = null;
        reminder.Show();
    }

    public static void OpenDetail()
    {
        lock (DetailLock)
        {
            if (_detailWindow == null)
            {
                if (_configService == null || _dutyService == null) return;
                _detailWindow = new DetailWindow(_configService, _dutyService);
                _detailWindow.Closed += (_, _) => _detailWindow = null;
                // 和设置窗口错开，避免两个窗口完全重叠
                _detailWindow.WindowStartupLocation = WindowStartupLocation.Manual;
                _detailWindow.Opened += (_, _) => PlaceNearTopRight(_detailWindow!);
            }
        }
        if (!_detailWindow!.IsVisible) _detailWindow.Show();
        _detailWindow.Activate();
    }

    /// <summary>把窗口放到屏幕右上角（留出面板与边距），并夹在可视区内。</summary>
    private static void PlaceNearTopRight(Window win)
    {
        var screen = win.Screens.ScreenFromWindow(win) ?? win.Screens.Primary;
        if (screen == null) return;
        var area = screen.WorkingArea;
        var scale = win.RenderScaling;
        var w = (int)Math.Round(win.Bounds.Width * scale);
        var h = (int)Math.Round(win.Bounds.Height * scale);
        var margin = (int)(24 * scale);
        var x = area.X + area.Width - w - margin;
        var y = area.Y + margin + (int)(44 * scale);
        win.Position = new PixelPoint(
            Math.Max(area.X, x),
            Math.Max(area.Y, Math.Min(y, area.Y + area.Height - h - margin)));
    }

    /// <summary>托盘/岛菜单里的"退出"：走正常关闭流程，释放单实例锁与托盘。</summary>
    public static void RequestExit()
    {
        if (Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
            desktop.Shutdown();
    }

    public static void ToggleIsland()
    {
        if (_islandWindow == null) return;
        if (_islandWindow.IsVisible) _islandWindow.Hide();
        else _islandWindow.Show();
    }

    private static async Task ForceUpdateAsync()
    {
        if (_configService == null) return;
        var info = await UpdateService.CheckAsync();
        if (info == null || !info.HasUpdate)
        {
            if (Current.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime d) d.Shutdown();
            return;
        }
        var win = new UpdateWindow(info, _configService);
        win.Show();
        win.BeginUpdate();
    }

    private static async Task AutoCheckUpdateAsync()
    {
        await Task.Delay(TimeSpan.FromSeconds(8));
        await CheckForUpdatesAsync(false);
    }

    public static async Task CheckForUpdatesAsync(bool manual = false)
    {
        if (_updateChecking || _configService == null) return;
        _updateChecking = true;
        try
        {
            var info = await UpdateService.CheckAsync();
            if (info == null)
            {
                if (manual) ShowMessage("暂时无法连接更新服务器，请稍后再试。", "检查更新");
                return;
            }
            if (!info.HasUpdate)
            {
                if (manual) ShowMessage($"当前已是最新版本 v{UpdateService.CurrentVersion}。", "检查更新");
                return;
            }
            if (!manual && !info.Force && info.Latest == _configService.Config.SkippedUpdateVersion)
                return;

            var win = new UpdateWindow(info, _configService);
            win.Show();
        }
        finally
        {
            _updateChecking = false;
        }
    }

    private static void ShowMessage(string message, string title)
    {
        var window = new Window { Title = title, Width = 360, Height = 160, WindowStartupLocation = WindowStartupLocation.CenterScreen };
        var tb = new TextBlock { Text = message, Margin = new Thickness(24), TextWrapping = Avalonia.Media.TextWrapping.Wrap, VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center };
        var ok = new Button { Content = "确定", HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Center, Margin = new Thickness(12) };
        ok.Click += (_, _) => window.Close();
        window.Content = new StackPanel { Children = { tb, ok } };
        window.Show();
    }

    public static void ShowWelcome()
    {
        if (_configService == null) return;
        var welcome = new WelcomeWindow(_configService);
        welcome.Show();
    }

    public static void OpenSettings(bool syncPage = false)
    {
        lock (SettingsLock)
        {
            if (_settingsWindow == null)
            {
                if (_configService == null) return;
                _settingsWindow = new SettingsWindow(_configService, _weatherService!, _syncService);
                _settingsWindow.Closed += (_, _) => _settingsWindow = null;
            }
        }
        if (syncPage) _settingsWindow!.ShowSyncPage();
        if (!_settingsWindow!.IsVisible) _settingsWindow.Show();
        _settingsWindow.Activate();
    }
}
