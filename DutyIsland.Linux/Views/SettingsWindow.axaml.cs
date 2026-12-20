using System;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using Avalonia.Media;
using DutyIsland.Services;
using DutyIsland.ViewModels;

namespace DutyIsland.Views;

public partial class SettingsWindow : Window
{
    private readonly StackPanel[] _pages;
    private UiAnim.Cancellable? _pageAnim;
    private readonly SyncService? _sync;
    private readonly ConfigService _config;
    private readonly WeatherService _weather;

    public SettingsWindow(ConfigService config, WeatherService weather, SyncService? sync = null)
    {
        InitializeComponent();
        _config = config;
        _weather = weather;
        DataContext = new SettingsViewModel(config, weather);
        _sync = sync;
        if (_sync != null) _sync.StateChanged += RefreshSyncUi;

        _pages = new[] { PageBasic, PageStudents, PageGroups, PageTasks, PageWeather, PageReminder, PageSync, PageAbout };
        NavList.SelectionChanged += (_, _) => ShowPage(NavList.SelectedIndex);

        Opened += (_, _) => PlayWindowEntrance();

        ShowPage(0, animate: false);
        RefreshSyncUi();
    }

    /// <summary>从托盘「云同步」入口打开时直接定位到云同步页。</summary>
    public void ShowSyncPage()
    {
        NavList.SelectedIndex = 6;
    }

    private void RefreshSyncUi()
    {
        var loggedIn = _sync?.IsLoggedIn == true;
        SyncLoginPanel.IsVisible = !loggedIn;
        SyncLoggedInPanel.IsVisible = loggedIn;
        if (!loggedIn) return;
        SyncUserLabel.Text = _sync!.Username;
        SyncStatusLabel.Text = _sync.Status;
    }

    /// <summary>同步后用最新配置重建界面模型，避免设置页显示的还是旧数据。</summary>
    private void ReloadViewModel()
    {
        DataContext = new SettingsViewModel(_config, _weather);
    }

    /// <summary>窗口整体：从 0.97 轻微放大 + 淡入，避免生硬弹出。</summary>
    private void PlayWindowEntrance()
    {
        var root = Content as Control;
        if (root == null) return;
        var scale = new ScaleTransform { ScaleX = 0.975, ScaleY = 0.975 };
        root.RenderTransform = scale;
        root.RenderTransformOrigin = new RelativePoint(0.5, 0.5, RelativeUnit.Relative);
        root.Opacity = 0;

        UiAnim.Run(TimeSpan.FromMilliseconds(320), t =>
        {
            var e = UiAnim.Ease.CubicOut(t);
            root.Opacity = Math.Min(1, t * 2.4);
            scale.ScaleX = scale.ScaleY = UiAnim.Lerp(0.975, 1, e);
        });
    }

    private void ShowPage(int index, bool animate = true)
    {
        if (index < 0 || index >= _pages.Length) return;

        for (var i = 0; i < _pages.Length; i++)
            _pages[i].IsVisible = i == index;

        var page = _pages[index];
        _pageAnim?.Cancel();

        var move = new TranslateTransform { Y = animate ? 16 : 0 };
        page.RenderTransform = move;
        page.Opacity = animate ? 0 : 1;

        if (!animate) return;

        _pageAnim = UiAnim.Run(TimeSpan.FromMilliseconds(320), t =>
        {
            var e = UiAnim.Ease.SpringSoft(t);
            page.Opacity = Math.Min(1, t * 2.2);
            move.Y = UiAnim.Lerp(16, 0, e);
        });

        // 内容块错峰浮现，让切换有"层次"而不是整体一块出现
        var children = page.Children.Take(7).ToList();
        for (var i = 0; i < children.Count; i++)
        {
            var child = children[i];
            var childMove = new TranslateTransform { X = 10 };
            child.RenderTransform = childMove;
            child.Opacity = 0;
            UiAnim.Run(TimeSpan.FromMilliseconds(360), t =>
            {
                var e = UiAnim.Ease.CubicOut(t);
                child.Opacity = Math.Min(1, t * 2.6);
                childMove.X = UiAnim.Lerp(10, 0, e);
            }, null, 40 + i * 32);
        }
    }

    private void OnStudentKey(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        if (DataContext is SettingsViewModel vm && !string.IsNullOrWhiteSpace(vm.NewStudentName))
            vm.AddStudentCommand.Execute(null);
        e.Handled = true;
    }

    private async void SyncLogin_Click(object? sender, RoutedEventArgs e)
    {
        if (_sync == null) return;
        var u = SyncUser.Text?.Trim() ?? string.Empty;
        var p = SyncPass.Text ?? string.Empty;
        if (string.IsNullOrEmpty(u) || string.IsNullOrEmpty(p)) { SyncMsg.Text = "请填写用户名和密码"; return; }
        SyncLoginBtn.IsEnabled = SyncRegisterBtn.IsEnabled = false;
        SyncMsg.Text = "登录中...";
        try
        {
            var r = await _sync.LoginAsync(u, p);
            SyncMsg.Text = r.msg;
            if (r.ok) { SyncPass.Text = string.Empty; ReloadViewModel(); }
        }
        catch (Exception ex)
        {
            SyncMsg.Text = "登录失败：" + ex.Message;
        }
        finally
        {
            SyncLoginBtn.IsEnabled = SyncRegisterBtn.IsEnabled = true;
            RefreshSyncUi();
        }
    }

    private async void SyncRegister_Click(object? sender, RoutedEventArgs e)
    {
        if (_sync == null) return;
        var u = SyncUser.Text?.Trim() ?? string.Empty;
        var p = SyncPass.Text ?? string.Empty;
        if (string.IsNullOrEmpty(u) || string.IsNullOrEmpty(p)) { SyncMsg.Text = "请填写用户名和密码"; return; }
        SyncLoginBtn.IsEnabled = SyncRegisterBtn.IsEnabled = false;
        SyncMsg.Text = "注册中...";
        try
        {
            var r = await _sync.RegisterAsync(u, p);
            SyncMsg.Text = r.msg;
            if (r.ok) { SyncPass.Text = string.Empty; ReloadViewModel(); }
        }
        catch (Exception ex)
        {
            SyncMsg.Text = "注册失败：" + ex.Message;
        }
        finally
        {
            SyncLoginBtn.IsEnabled = SyncRegisterBtn.IsEnabled = true;
            RefreshSyncUi();
        }
    }

    private async void SyncNow_Click(object? sender, RoutedEventArgs e)
    {
        if (_sync == null) return;
        SyncNowBtn.IsEnabled = false;
        SyncStatusMsg.Text = "同步中...";
        try
        {
            var r = await _sync.SyncNowAsync();
            SyncStatusMsg.Text = r.msg;
            if (r.ok) ReloadViewModel();
        }
        catch (Exception ex)
        {
            SyncStatusMsg.Text = "同步失败：" + ex.Message;
        }
        finally
        {
            RefreshSyncUi();
            SyncNowBtn.IsEnabled = true;
        }
    }

    private async void SyncPull_Click(object? sender, RoutedEventArgs e)
    {
        if (_sync == null) return;
        SyncPullBtn.IsEnabled = false;
        SyncStatusMsg.Text = "拉取中...";
        try
        {
            var r = await _sync.PullAsync(force: true);
            SyncStatusMsg.Text = r.msg;
            if (r.ok) ReloadViewModel();
        }
        catch (Exception ex)
        {
            SyncStatusMsg.Text = "拉取失败：" + ex.Message;
        }
        finally
        {
            RefreshSyncUi();
            SyncPullBtn.IsEnabled = true;
        }
    }

    private void SyncLogout_Click(object? sender, RoutedEventArgs e)
    {
        _sync?.Logout();
        SyncMsg.Text = string.Empty;
        SyncStatusMsg.Text = string.Empty;
        RefreshSyncUi();
    }
}
