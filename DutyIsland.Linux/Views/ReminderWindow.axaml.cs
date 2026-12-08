using Avalonia;
using Avalonia.Controls;
using Avalonia.Markup.Xaml;
using Avalonia.Media;
using Avalonia.Threading;
using DutyIsland.Models;

namespace DutyIsland.Views;

public partial class ReminderWindow : Window
{
    private readonly DispatcherTimer _countdownTimer;
    private readonly int _duration;
    private System.Diagnostics.Stopwatch? _stopwatch;
    private readonly ScaleTransform _scale = new() { ScaleX = 1, ScaleY = 1 };
    private readonly TranslateTransform _translate = new() { Y = 0 };
    private bool _closing;

    public ReminderWindow(DailyDuty duty, List<string> tasks, int duration)
    {
        InitializeComponent();
        _duration = Math.Max(1, duration);

        if (duty.Students.Count > 0)
        {
            NamesText.Text = string.Join(" · ", duty.Students.Select(s => s.Name));
        }
        else
        {
            NamesText.Text = "尚未设置值日名单，请先在「设置 → 名单」中添加学生。";
        }

        TaskList.ItemsSource = tasks.Count > 0 ? tasks : new List<string> { "暂无值日任务，可在「设置 → 任务」中添加。" };
        CloseBtn.Click += (_, _) => _ = CloseWithAnimation();

        Card.RenderTransform = new TransformGroup { Children = { _scale, _translate } };
        Card.RenderTransformOrigin = new RelativePoint(0.5, 0.5, RelativeUnit.Relative);

        var screen = Screens.ScreenFromWindow(this) ?? Screens.Primary;
        if (screen != null)
        {
            var area = screen.WorkingArea;
            var scale = RenderScaling;
            Position = new PixelPoint(
                area.X + (int)(area.Width - Bounds.Width * scale) - 24,
                area.Y + (int)(area.Height - Bounds.Height * scale) - 24);
        }

        _countdownTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(100) };
        _countdownTimer.Tick += CountdownTimer_Tick;
    }

    protected override void OnOpened(EventArgs e)
    {
        base.OnOpened(e);
        Card.Opacity = 0;
        _translate.Y = 80;
        _scale.ScaleX = _scale.ScaleY = 0.85;

        UiAnim.Run(TimeSpan.FromMilliseconds(650), t =>
        {
            Card.Opacity = UiAnim.Lerp(0, 1, t);
            _translate.Y = UiAnim.Lerp(80, 0, t);
            var s = UiAnim.Lerp(0.85, 1, t);
            _scale.ScaleX = _scale.ScaleY = s;
        }, UiAnim.Ease.BackOut(0.4));

        Dispatcher.UIThread.Post(() =>
        {
            var width = Math.Max(1, TimeBarTrack.Bounds.Width - 4);
            UiAnim.Run(TimeSpan.FromSeconds(_duration), t => TimeBar.Width = width * t, UiAnim.Ease.CubicInOut);
        }, DispatcherPriority.Loaded);

        _stopwatch = System.Diagnostics.Stopwatch.StartNew();
        _countdownTimer.Start();
    }

    private void CountdownTimer_Tick(object? sender, EventArgs e)
    {
        if (_stopwatch == null) return;
        var left = Math.Max(0, _duration - _stopwatch.Elapsed.TotalSeconds);
        CountdownText.Text = $"{Math.Ceiling(left):0} 秒后关闭";
        if (left <= 0 && !_closing)
        {
            _closing = true;
            _countdownTimer.Stop();
            _ = CloseWithAnimation();
        }
    }

    private async Task CloseWithAnimation()
    {
        if (_closing) return;
        _closing = true;
        _countdownTimer.Stop();
        var from = Card.Opacity;
        await UiAnim.RunAsync(TimeSpan.FromMilliseconds(300), t =>
        {
            Card.Opacity = UiAnim.Lerp(from, 0, t);
            _translate.Y = UiAnim.Lerp(0, 40, t);
        }, UiAnim.Ease.CubicOut);
        Close();
    }
}
