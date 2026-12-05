using System;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using DutyIsland.Services;
using Brush = System.Windows.Media.Brush;
using Brushes = System.Windows.Media.Brushes;
using Application = System.Windows.Application;

namespace DutyIsland.Views;

public partial class UpdateWindow : Window
{
    private readonly UpdateInfo _info;
    private readonly ConfigService _config;
    private bool _busy;

    // 平滑进度：UI 显示值缓动逼近目标值，避免秒下时进度条一闪而过
    private readonly DispatcherTimer _progressTimer;
    private double _targetPercent;
    private double _displayPercent;
    private readonly Stopwatch _sw = new();
    private long _lastBytes;
    private double _lastBytesAt;
    private double _speedBytesPerSec;

    public UpdateWindow(UpdateInfo info, ConfigService config)
    {
        InitializeComponent();
        _info = info;
        _config = config;

        CurrentVerText.Text = $"当前 v{UpdateService.CurrentVersion}";
        VersionText.Text = $"新版本 v{info.Latest} 已发布";
        TitleText.Text = string.IsNullOrWhiteSpace(info.Title) ? "建议更新到最新版本以获得改进" : info.Title;
        ChangelogBox.Text = string.IsNullOrWhiteSpace(info.Changelog) ? "本次更新暂无详细说明。" : info.Changelog;
        MetaText.Text = $"发布于 {info.PublishedAt}   ·   {(info.Size / 1024.0 / 1024.0):F1} MB" +
                        (info.Force ? "   ·   强制更新" : "");

        if (info.Force) LaterBtn.Visibility = Visibility.Collapsed;

        _progressTimer = new DispatcherTimer(DispatcherPriority.Render)
        {
            Interval = TimeSpan.FromMilliseconds(30)
        };
        _progressTimer.Tick += ProgressTimer_Tick;
        Closed += (_, _) => _progressTimer.Stop();
    }

    private void ProgressTimer_Tick(object? sender, EventArgs e)
    {
        // 缓动靠近目标：差距大时快、接近时慢，最后 1% 慢慢爬
        var diff = _targetPercent - _displayPercent;
        if (Math.Abs(diff) < 0.15)
        {
            _displayPercent = _targetPercent;
        }
        else
        {
            _displayPercent += diff * 0.12;
        }

        var pct = Math.Min(100, Math.Max(0, _displayPercent));
        var barWidth = ActualProgressWidth * pct / 100.0;
        ProgressFill.Width = barWidth;
        PercentText.Text = $"{pct:0}%";

        if (_displayPercent >= _targetPercent && _targetPercent >= 100)
            _progressTimer.Stop();
    }

    private double ActualProgressWidth => Math.Max(120, ProgressPanel.ActualWidth - 4);

    /// <summary>供自动化/命令行入口直接触发与点击「立即更新」相同的完整流程</summary>
    public void BeginUpdate() => Update_Click(this, new RoutedEventArgs());

    private async void Update_Click(object sender, RoutedEventArgs e)
    {
        if (_busy) return;
        _busy = true;
        UpdateBtn.IsEnabled = false;
        LaterBtn.IsEnabled = false;
        ProgressPanel.Visibility = Visibility.Visible;
        // 展开固定进度行并增高窗口，确保进度条始终可见
        ProgressRow.Height = new GridLength(144);
        Height = 500 + 144;
        Top -= 72; // 保持窗口中心大致不变
        StatusText.Foreground = Brushes.DeepSkyBlue;
        StatusText.Text = "正在准备更新…";

        _displayPercent = 0;
        _targetPercent = 0;
        ProgressFill.Width = 0;
        PercentText.Text = "0%";
        _sw.Restart();
        _lastBytes = 0;
        _lastBytesAt = 0;
        _speedBytesPerSec = 0;
        _progressTimer.Start();

        try
        {
            var progress = new Progress<UpdateProgress>(OnProgress);
            var dir = await UpdateService.DownloadAsync(_info, progress);

            // 等进度条动画爬到 100% 再关闭，确保用户看得见（最多等 3 秒，防异常卡死）
            _targetPercent = 100;
            var waitSw = Stopwatch.StartNew();
            while (_displayPercent < 99.5 && waitSw.ElapsedMilliseconds < 3000)
                await System.Threading.Tasks.Task.Delay(30);

            StatusText.Foreground = Brushes.LightGreen;
            StatusText.Text = "下载完成，即将自动重启完成更新…";

            UpdateService.Apply(dir);
            Application.Current.Shutdown();
        }
        catch (Exception ex)
        {
            try
            {
                System.IO.File.WriteAllText(
                    System.IO.Path.Combine(System.IO.Path.GetTempPath(), "DutyIslandUpdate", "update-error.log"),
                    $"URL={_info.DownloadUrl}\r\nSIZE={_info.Size}\r\nSHA={_info.Sha256}\r\n{ex}");
            }
            catch { }
            _progressTimer.Stop();
            StatusText.Foreground = Brushes.OrangeRed;
            StatusText.Text = "更新失败：" + ex.Message;
            UpdateBtn.IsEnabled = true;
            LaterBtn.IsEnabled = true;
            _busy = false;
        }
    }

    private void OnProgress(UpdateProgress p)
    {
        // 阶段进度映射到总进度条
        _targetPercent = p.Percent;

        switch (p.Stage)
        {
            case UpdateStage.Preparing:
                SetStep(0);
                StepLabel.Text = "准备更新…";
                StatusText.Foreground = Brushes.DeepSkyBlue;
                StatusText.Text = "正在连接更新服务器…";
                break;

            case UpdateStage.Downloading:
                SetStep(1);
                StepLabel.Text = "下载更新包 (1/4)";
                StatusText.Foreground = Brushes.DeepSkyBlue;
                StatusText.Text = "正在下载更新包…";

                // 速度计算
                var now = _sw.Elapsed.TotalSeconds;
                if (now > _lastBytesAt + 0.2 && p.BytesRead > _lastBytes)
                {
                    _speedBytesPerSec = (p.BytesRead - _lastBytes) / (now - _lastBytesAt);
                    _lastBytes = p.BytesRead;
                    _lastBytesAt = now;
                }
                SpeedText.Text = _speedBytesPerSec > 0 ? $"{FormatSpeed(_speedBytesPerSec)}" : "";
                var remain = p.TotalBytes - p.BytesRead;
                EtaText.Text = _speedBytesPerSec > 0 && remain > 0
                    ? $"剩余 {TimeSpan.FromSeconds(remain / _speedBytesPerSec):mm\\:ss}"
                    : "";
                break;

            case UpdateStage.Verifying:
                SetStep(2);
                StepLabel.Text = "校验完整性 (2/4)";
                StatusText.Foreground = Brushes.DeepSkyBlue;
                StatusText.Text = "正在校验更新包完整性…";
                SpeedText.Text = "";
                EtaText.Text = "";
                break;

            case UpdateStage.Extracting:
                SetStep(3);
                StepLabel.Text = "解压文件 (3/4)";
                StatusText.Foreground = Brushes.DeepSkyBlue;
                StatusText.Text = "正在解压更新文件…";
                break;

            case UpdateStage.Installing:
                SetStep(4);
                StepLabel.Text = "安装更新 (4/4)";
                StatusText.Foreground = Brushes.LightGreen;
                StatusText.Text = "校验通过，正在安装更新…";
                break;

            case UpdateStage.Done:
                SetStep(4);
                StepLabel.Text = "更新完成";
                break;
        }
    }

    private void SetStep(int activeIndex)
    {
        var dots = new[] { Step1, Step2, Step3, Step4, Step5 };
        for (var i = 0; i < dots.Length; i++)
        {
            var done = i < activeIndex;
            var active = i == activeIndex;
            dots[i].Background = done || active ? (Brush)new BrushConverter().ConvertFromString("#5B8DEF")!
                                                : (Brush)new BrushConverter().ConvertFromString("#3A3A3C")!;
            dots[i].BorderThickness = new Thickness(0);
            if (dots[i].Child is TextBlock tb)
                tb.Foreground = Brushes.White;
        }

        // 连线填充到当前步骤中心
        var width = Math.Max(120, ProgressPanel.ActualWidth - 22);
        StepLineFill.Width = width * activeIndex / 4.0;
    }

    private static string FormatSpeed(double bytesPerSec)
    {
        if (bytesPerSec >= 1024 * 1024) return $"{(bytesPerSec / 1024 / 1024):F1} MB/s";
        if (bytesPerSec >= 1024) return $"{(bytesPerSec / 1024):F0} KB/s";
        return $"{bytesPerSec:F0} B/s";
    }

    private void Later_Click(object sender, RoutedEventArgs e)
    {
        // 记住跳过的版本，避免每次启动重复提示；强制更新不可跳过
        if (!_info.Force)
        {
            _config.Config.SkippedUpdateVersion = _info.Latest;
            _config.Save();
        }
        Close();
    }
}
