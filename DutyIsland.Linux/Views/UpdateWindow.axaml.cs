using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using DutyIsland.Services;

namespace DutyIsland.Views;

public partial class UpdateWindow : Window
{
    private readonly UpdateInfo _info;
    private readonly ConfigService _config;
    private bool _busy;
    private bool _completed;

    private double _targetPercent;
    private double _displayPercent;
    private double _actualWidth = 460;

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
        if (info.Force) LaterBtn.IsVisible = false;

        Body.Opacity = 0;
        var shift = new Avalonia.Media.TranslateTransform { Y = 14 };
        Body.RenderTransform = shift;
        UiAnim.Run(TimeSpan.FromMilliseconds(360), t =>
        {
            Body.Opacity = Math.Min(1, t * 1.8);
            shift.Y = UiAnim.Lerp(14, 0, t);
        }, UiAnim.Ease.CubicOut);
        UiAnim.Run(TimeSpan.FromMilliseconds(420), t =>
        {
            UpdateBtn.Opacity = Math.Min(1, t * 1.5);
            LaterBtn.Opacity = Math.Min(1, t * 1.5);
        }, UiAnim.Ease.CubicOut, 120);
    }


    /// <summary>命令行入口直接触发完整更新流程</summary>
    public void BeginUpdate() => Update_Click(this, new RoutedEventArgs());

    private void Later_Click(object? sender, RoutedEventArgs e)
    {
        _config.Config.SkippedUpdateVersion = _info.Latest;
        _config.Save();
        Close();
    }

    private async void Update_Click(object? sender, RoutedEventArgs e)
    {
        if (_busy) return;
        if (_completed) { Close(); return; }
        _busy = true;
        UpdateBtn.IsEnabled = false;
        LaterBtn.IsEnabled = false;
        ProgressPanel.IsVisible = true;
        StatusText.Text = "正在准备更新…";
        _displayPercent = 0;
        _targetPercent = 0;
        PercentText.Text = "0%";

        var progress = new Progress<UpdateProgress>(p =>
        {
            Dispatcher.UIThread.Post(() =>
            {
                _targetPercent = p.Percent;
                StatusText.Text = p.Stage switch
                {
                    UpdateStage.Downloading => "正在下载更新包…",
                    UpdateStage.Verifying => "正在校验文件…",
                    UpdateStage.Extracting => "正在解压…",
                    UpdateStage.Installing => "正在安装…",
                    _ => StatusText.Text
                };
                if (p.TotalBytes > 0)
                    SpeedText.Text = $"{p.BytesRead / 1024.0 / 1024.0:F1} / {p.TotalBytes / 1024.0 / 1024.0:F1} MB";
            });
        });

        try
        {
            var filesDir = await UpdateService.DownloadAsync(_info, progress);
            await Task.Delay(400);
            UpdateService.Apply(filesDir);
            _completed = true;
            StatusText.Text = "更新完成，正在重启…";
            UpdateBtn.Content = "关闭";
            UpdateBtn.IsEnabled = true;
            await Task.Delay(1200);
            Close();
        }
        catch (Exception ex)
        {
            StatusText.Text = $"更新失败：{ex.Message}";
            SpeedText.Text = "可稍后重试，或前往官网手动下载。";
            UpdateBtn.Content = "重试";
            UpdateBtn.IsEnabled = true;
            _busy = false;
        }
    }

    public override void Show()
    {
        base.Show();
        LayoutUpdated += (_, _) =>
        {
            _actualWidth = Math.Max(120, ProgressPanel.Bounds.Width - 4);
            var p = Math.Min(100, Math.Max(0, _displayPercent));
            ProgressFill.Width = _actualWidth * p / 100.0;
        };
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(30) };
        timer.Tick += (_, _) =>
        {
            var diff = _targetPercent - _displayPercent;
            if (Math.Abs(diff) < 0.15) _displayPercent = _targetPercent;
            else _displayPercent += diff * 0.12;
            var pct = Math.Min(100, Math.Max(0, _displayPercent));
            PercentText.Text = $"{pct:0}%";
            ProgressFill.Width = _actualWidth * pct / 100.0;
        };
        Closed += (_, _) => timer.Stop();
        timer.Start();
    }
}
