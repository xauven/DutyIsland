using System.Threading;
using System.Windows;
using System.Windows.Forms;
using System.Windows.Threading;
using DutyIsland.Services;
using DutyIsland.Views;
using Application = System.Windows.Application;
using ContextMenuStrip = System.Windows.Forms.ContextMenuStrip;
using NotifyIcon = System.Windows.Forms.NotifyIcon;
using ToolStripMenuItem = System.Windows.Forms.ToolStripMenuItem;

namespace DutyIsland;

public partial class App : Application
{
    private static ConfigService? _configService;
    private static DutyService? _dutyService;
    private static WeatherService? _weatherService;
    private static IslandWindow? _islandWindow;
    private static NotifyIcon? _trayIcon;
    private static SettingsWindow? _settingsWindow;
    private static DispatcherTimer? _reminderTimer;
    private static DispatcherTimer? _weatherTimer;
    private static DispatcherTimer? _syncTimer;
    private static DispatcherTimer? _syncDebounceTimer;
    private static SyncService? _syncService;
    private static string _lastReminderDate = string.Empty;
    private static bool _updateChecking;

    /// <summary>供设置页「云同步」访问</summary>
    public static SyncService? Sync => _syncService;

    // 单实例锁：禁止多开。名称加用户 SID 避免多用户会话互相干扰。
    private static Mutex? _instanceMutex;
    private const string MutexName = "DutyIsland_SingleInstance";

    private static readonly object SettingsLock = new();
    private static readonly object DetailLock = new();
    private static DetailWindow? _detailWindow;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        // 已有实例运行时不再启动第二个，只把已有窗口唤到前台
        _instanceMutex = new Mutex(true, MutexName, out var createdNew);
        if (!createdNew)
        {
            _instanceMutex.Dispose();
            _instanceMutex = null;
            BringExistingInstanceToFront();
            Shutdown();
            return;
        }

        _configService = new ConfigService();
        _configService.Load();
        _dutyService = new DutyService(_configService);
        _weatherService = new WeatherService();
        _weatherService.LoadCache();
        _syncService = new SyncService(_configService);

        _islandWindow = new IslandWindow(_configService, _dutyService, _weatherService);
        _islandWindow.Show();

        // 首次打开、或上次未完成设置就退出时，立即显示使用向导。
        var debugMode = e.Args.Contains("--settings") || e.Args.Contains("--reminder")
                        || e.Args.Contains("--update");
        if (!_configService.Config.SetupCompleted && !debugMode)
            ShowWelcome();

        SetupTray();
        SetupReminder();
        SetupWeather();
        SetupSync();

        if (e.Args.Contains("--settings"))
            OpenSettings();
        if (e.Args.Contains("--reminder"))
            ShowReminder();
        if (e.Args.Contains("--update"))
            _ = ForceUpdateAsync();

        // 已完成首次设置后，启动 8 秒静默检查更新
        if (_configService.Config.SetupCompleted && !debugMode)
            _ = AutoCheckUpdateAsync();
    }

    /// <summary>命令行自动化入口：直接执行「检查 → 下载 → 校验 → 替换 → 重启」</summary>
    private static async Task ForceUpdateAsync()
    {
        if (_configService == null) return;
        var info = await UpdateService.CheckAsync();
        if (info == null || !info.HasUpdate)
        {
            // 没有可用更新时直接退出，方便自动化判断结果
            Current.Shutdown();
            return;
        }
        await Current.Dispatcher.InvokeAsync(() =>
        {
            var win = new UpdateWindow(info, _configService);
            win.Show();
            win.Activate();
            win.BeginUpdate();
        });
    }

    private void SetupTray()
    {
        _trayIcon = new NotifyIcon
        {
            Icon = LoadAppIcon(),
            Text = "班级值日 · DutyIsland",
            Visible = true
        };

        var menu = new ContextMenuStrip();
        menu.Items.Add(new ToolStripMenuItem("今日值日", null, (_, _) => OpenDetail()));
        menu.Items.Add(new ToolStripMenuItem("显示/隐藏灵动岛", null, (_, _) => ToggleIsland()));
        menu.Items.Add(new ToolStripMenuItem("立即提醒", null, (_, _) => ShowReminder()));
        menu.Items.Add(new ToolStripMenuItem("检查更新", null, (_, _) => _ = CheckForUpdatesAsync(true)));
        menu.Items.Add(new ToolStripMenuItem("云同步...", null, (_, _) => OpenSettings(syncPage: true)));
        menu.Items.Add(new ToolStripMenuItem("设置...", null, (_, _) => OpenSettings()));
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(new ToolStripMenuItem("退出", null, (_, _) => ExitApp()));

        _trayIcon.ContextMenuStrip = menu;
        _trayIcon.DoubleClick += (_, _) => OpenDetail();
    }

    /// <summary>天气：启动立即刷新一次，之后每 30 分钟刷新</summary>
    private void SetupWeather()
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
        // 自动定位模式不传城市；手动模式传城市名
        var city = cfg.WeatherAutoLocate ? null : cfg.WeatherCity;
        await _weatherService.RefreshAsync(city, cfg.WeatherAutoLocate);
    }

    /// <summary>
    /// 云同步：已登录时每 10 秒轮询一次；本机配置变化后 2 秒防抖上传。
    /// </summary>
    private void SetupSync()
    {
        if (_syncService == null || _configService == null) return;

        // 启动时立刻同步一次（登录状态下）
        if (_syncService.IsLoggedIn)
            _ = _syncService.PollOnceAsync();

        _syncTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(10) };
        _syncTimer.Tick += (_, _) => _ = _syncService.PollOnceAsync();
        _syncTimer.Start();

        // 配置变化防抖上传：设置页每次自动保存都会触发 ConfigChanged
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

    /// <summary>定时提醒：每30秒检查一次是否到提醒时间</summary>
    private void SetupReminder()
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
        var cfg = _configService.Config;
        var duty = _dutyService.GetDuty(DateTime.Today);
        var tasks = cfg.Tasks.Select(t => $"{t.Icon} {t.Name}").ToList();
        var reminder = new ReminderWindow(duty, tasks, cfg.ReminderDuration);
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
            }
        }
        if (!_detailWindow.IsVisible)
            _detailWindow.Show();
        _detailWindow.Activate();
    }

    public static void ToggleIsland()
    {
        if (_islandWindow == null) return;
        if (_islandWindow.IsVisible)
            _islandWindow.Hide();
        else
            _islandWindow.Show();
    }

    private static async Task AutoCheckUpdateAsync()
    {
        await Task.Delay(TimeSpan.FromSeconds(8));
        await CheckForUpdatesAsync(false);
    }

    /// <summary>检查更新。manual=true 为用户手动触发，会给出结果提示</summary>
    public static async Task CheckForUpdatesAsync(bool manual = false)
    {
        if (_updateChecking || _configService == null) return;
        _updateChecking = true;
        try
        {
            var info = await UpdateService.CheckAsync();
            if (info == null)
            {
                if (manual)
                    System.Windows.MessageBox.Show("暂时无法连接更新服务器，请稍后再试。", "检查更新",
                        System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Information);
                return;
            }
            if (!info.HasUpdate)
            {
                if (manual)
                    System.Windows.MessageBox.Show($"当前已是最新版本 v{UpdateService.CurrentVersion}。", "检查更新",
                        System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Information);
                return;
            }
            if (!manual && !info.Force && info.Latest == _configService.Config.SkippedUpdateVersion)
                return;

            await Current.Dispatcher.InvokeAsync(() =>
            {
                var win = new UpdateWindow(info, _configService);
                win.Show();
                win.Activate();
            });
        }
        finally
        {
            _updateChecking = false;
        }
    }

    public static void ShowWelcome()
    {
        if (_configService == null) return;
        var welcome = new WelcomeWindow(_configService) { Topmost = true };
        welcome.Show();
        welcome.Activate();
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

        if (syncPage) _settingsWindow.ShowSyncPage();
        if (!_settingsWindow.IsVisible)
            _settingsWindow.Show();
        _settingsWindow.Activate();
    }

    public static void ExitApp()
    {
        _trayIcon?.Dispose();
        Current.Shutdown();
    }

    /// <summary>已有实例在运行时，把它已有的窗口唤到前台（不启动第二个）</summary>
    private static void BringExistingInstanceToFront()
    {
        try
        {
            var procs = System.Diagnostics.Process.GetProcessesByName("DutyIsland");
            foreach (var p in procs)
            {
                if (p.Id == System.Diagnostics.Process.GetCurrentProcess().Id) continue;
                var h = p.MainWindowHandle;
                if (h != IntPtr.Zero)
                {
                    NativeMethods.ShowWindow(h, 9); // SW_RESTORE
                    NativeMethods.SetForegroundWindow(h);
                }
            }
        }
        catch { /* 唤不回就算了，托盘图标仍在 */ }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _syncTimer?.Stop();
        _syncDebounceTimer?.Stop();
        _trayIcon?.Dispose();
        _instanceMutex?.Dispose();
        _instanceMutex = null;
        base.OnExit(e);
    }

private static System.Drawing.Icon LoadAppIcon()
    {
        try
        {
            var path = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "AppIcon.ico");
            if (System.IO.File.Exists(path))
                return new System.Drawing.Icon(path, 32, 32);
        }
        catch { }
        // 兜底：程序化绘制
        using var bmp = new System.Drawing.Bitmap(32, 32);
        using var g = System.Drawing.Graphics.FromImage(bmp);
        g.Clear(System.Drawing.Color.Transparent);
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        using var bg = new System.Drawing.SolidBrush(System.Drawing.Color.FromArgb(91, 141, 239));
        g.FillRectangle(bg, 2, 2, 28, 28);
        using var pen = new System.Drawing.Pen(System.Drawing.Color.White, 3);
        g.DrawLines(pen, new[]
        {
            new System.Drawing.Point(9, 17), new System.Drawing.Point(14, 22), new System.Drawing.Point(23, 11)
        });
        return System.Drawing.Icon.FromHandle(bmp.GetHicon());
    }
}

internal static class NativeMethods
{
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    public static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    public static extern bool SetForegroundWindow(IntPtr hWnd);
}
