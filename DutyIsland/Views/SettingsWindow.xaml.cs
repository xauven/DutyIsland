using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Animation;
using DutyIsland.Services;
using DutyIsland.ViewModels;

namespace DutyIsland.Views;

public partial class SettingsWindow : Window
{
    private readonly SettingsViewModel _vm;
    private readonly WeatherService? _weather;
    private readonly SyncService? _sync;
    private StackPanel? _currentPage;

    public SettingsWindow(ConfigService config, WeatherService? weather = null, SyncService? sync = null)
    {
        InitializeComponent();
        _weather = weather;
        _sync = sync;
        _vm = new SettingsViewModel(config, weather);
        DataContext = _vm;
        _currentPage = PageBasic;
        if (_sync != null) _sync.StateChanged += RefreshSyncState;
        Loaded += (_, _) => RefreshSyncState();
    }

    /// <summary>供托盘菜单直接打开云同步页</summary>
    public void ShowSyncPage()
    {
        NavSync.IsChecked = true;
        ShowPage(PageSync);
    }

    // 左侧导航：切换显示的页面（带淡入动画）
    private void ShowPage(StackPanel target)
    {
        if (_currentPage == target) return;
        _currentPage = target;

        PageBasic.Visibility = target == PageBasic ? Visibility.Visible : Visibility.Collapsed;
        PageStudents.Visibility = target == PageStudents ? Visibility.Visible : Visibility.Collapsed;
        PageGroups.Visibility = target == PageGroups ? Visibility.Visible : Visibility.Collapsed;
        PageTasks.Visibility = target == PageTasks ? Visibility.Visible : Visibility.Collapsed;
        PageRotation.Visibility = target == PageRotation ? Visibility.Visible : Visibility.Collapsed;
        PageComponents.Visibility = target == PageComponents ? Visibility.Visible : Visibility.Collapsed;
        PageReminder.Visibility = target == PageReminder ? Visibility.Visible : Visibility.Collapsed;
        PageAppearance.Visibility = target == PageAppearance ? Visibility.Visible : Visibility.Collapsed;
        PageSync.Visibility = target == PageSync ? Visibility.Visible : Visibility.Collapsed;

        var fade = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(220))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
        };
        var slide = new ThicknessAnimation(
            new Thickness(0, 10, 0, 0), new Thickness(0),
            TimeSpan.FromMilliseconds(220))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
        };
        target.BeginAnimation(OpacityProperty, fade);
        target.BeginAnimation(MarginProperty, slide);
    }

    private void Nav_Basic(object sender, RoutedEventArgs e) => ShowPage(PageBasic);
    private void Nav_Students(object sender, RoutedEventArgs e) => ShowPage(PageStudents);
    private void Nav_Groups(object sender, RoutedEventArgs e) => ShowPage(PageGroups);
    private void Nav_Tasks(object sender, RoutedEventArgs e) => ShowPage(PageTasks);
    private void Nav_Rotation(object sender, RoutedEventArgs e) => ShowPage(PageRotation);
    private void Nav_Components(object sender, RoutedEventArgs e) => ShowPage(PageComponents);
    private void Nav_ReminderPage(object sender, RoutedEventArgs e) => ShowPage(PageReminder);
    private void Nav_Appearance(object sender, RoutedEventArgs e) => ShowPage(PageAppearance);
    private void Nav_Sync(object sender, RoutedEventArgs e) { ShowPage(PageSync); RefreshSyncState(); }

    /// <summary>设置已自动保存，标题栏对勾只给反馈、不关闭窗口</summary>
    private void Save_Click(object sender, RoutedEventArgs e)
    {
        _vm.SaveCommand.Execute(null);
        SaveTip.Visibility = Visibility.Visible;
        SaveTip.Opacity = 1;
        var fade = new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(500))
        {
            BeginTime = TimeSpan.FromMilliseconds(900)
        };
        fade.Completed += (_, _) => SaveTip.Visibility = Visibility.Collapsed;
        SaveTip.BeginAnimation(OpacityProperty, fade);
    }

    /// <summary>刷新天气按钮</summary>
    private async void RefreshWeather_Click(object sender, RoutedEventArgs e)
    {
        if (_weather == null) return;
        WeatherRefreshIcon.Text = "⟳";
        await _weather.RefreshAsync(_vm.WeatherAutoLocate ? null : _vm.WeatherCity, _vm.WeatherAutoLocate);
        WeatherRefreshIcon.Text = "↻";
    }

    #region 云同步

    private string SyncUser => SyncUserBox.Text.Trim();
    private string SyncPass => SyncPassBox.Password;

    private void RefreshSyncState()
    {
        if (_sync == null) return;
        var logged = _sync.IsLoggedIn;
        SyncLoginCard.Visibility = logged ? Visibility.Collapsed : Visibility.Visible;
        SyncStatusCard.Visibility = logged ? Visibility.Visible : Visibility.Collapsed;
        if (logged)
        {
            SyncUserLabel.Text = _sync.Username;
            SyncStateLabel.Text = string.IsNullOrEmpty(_sync.LastError)
                ? _sync.Status
                : _sync.Status + "（" + _sync.LastError + "）";
        }
    }

    private async void SyncLogin_Click(object sender, RoutedEventArgs e)
    {
        if (_sync == null) return;
        if (string.IsNullOrEmpty(SyncUser) || string.IsNullOrEmpty(SyncPass))
        {
            SyncHint.Text = "请填写用户名和密码";
            return;
        }
        SyncLoginBtn.IsEnabled = SyncRegisterBtn.IsEnabled = false;
        SyncHint.Text = "正在登录并同步...";
        try
        {
            var (ok, msg) = await _sync.LoginAsync(SyncUser, SyncPass);
            SyncHint.Text = msg;
            // 登录会以云端配置覆盖本机，必须把设置页界面一起刷新
            if (ok) _vm.ReloadFromConfig();
        }
        catch (Exception ex)
        {
            SyncHint.Text = "登录失败：" + ex.Message;
        }
        finally
        {
            SyncLoginBtn.IsEnabled = SyncRegisterBtn.IsEnabled = true;
            RefreshSyncState();
        }
    }

    private async void SyncRegister_Click(object sender, RoutedEventArgs e)
    {
        if (_sync == null) return;
        if (string.IsNullOrEmpty(SyncUser) || string.IsNullOrEmpty(SyncPass))
        {
            SyncHint.Text = "请填写用户名和密码";
            return;
        }
        SyncLoginBtn.IsEnabled = SyncRegisterBtn.IsEnabled = false;
        SyncHint.Text = "正在注册...";
        try
        {
            var (ok, msg) = await _sync.RegisterAsync(SyncUser, SyncPass);
            SyncHint.Text = msg;
            if (ok) _vm.ReloadFromConfig();
        }
        catch (Exception ex)
        {
            SyncHint.Text = "注册失败：" + ex.Message;
        }
        finally
        {
            SyncLoginBtn.IsEnabled = SyncRegisterBtn.IsEnabled = true;
            RefreshSyncState();
        }
    }

    private async void SyncNow_Click(object sender, RoutedEventArgs e)
    {
        if (_sync == null) return;
        SyncStateLabel.Text = "正在同步...";
        try
        {
            var (ok, msg) = await _sync.SyncNowAsync();
            SyncStateLabel.Text = msg;
            // 同步后界面必须刷新，否则用户看到的是旧数据，误以为「没变」
            if (ok) _vm.ReloadFromConfig();
        }
        catch (Exception ex)
        {
            SyncStateLabel.Text = "同步失败：" + ex.Message;
        }
    }

    private async void SyncPull_Click(object sender, RoutedEventArgs e)
    {
        if (_sync == null) return;
        SyncStateLabel.Text = "正在拉取...";
        try
        {
            var (ok, msg) = await _sync.PullAsync(force: true);
            SyncStateLabel.Text = msg;
            if (ok) _vm.ReloadFromConfig();
        }
        catch (Exception ex)
        {
            SyncStateLabel.Text = "拉取失败：" + ex.Message;
        }
    }

    private void SyncLogout_Click(object sender, RoutedEventArgs e)
    {
        _sync?.Logout();
        SyncHint.Text = "已退出登录";
        RefreshSyncState();
    }

    #endregion
}
