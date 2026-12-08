using Avalonia;
using Avalonia.Controls;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using DutyIsland.Models;

namespace DutyIsland.Views;

public partial class ReminderWindow : Window
{
    private readonly DispatcherTimer _countdownTimer;
    private readonly int _duration;
    private int _elapsed;

    public ReminderWindow(DailyDuty duty, List<string> tasks, int duration)
    {
        InitializeComponent();
        _duration = Math.Max(1, duration);

        NamesText.Text = duty.Students.Count > 0
            ? string.Join(" · ", duty.Students.Select(s => s.Name))
            : "今日暂无安排";
        TaskList.ItemsSource = tasks;

        var screen = Screens.Primary;
        if (screen != null)
        {
            var area = screen.WorkingArea;
            Position = new PixelPoint(
                area.X + area.Width - (int)Width - 24,
                area.Y + area.Height - (int)Height - 24);
        }

        _countdownTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) };
        _countdownTimer.Tick += CountdownTimer_Tick;
    }


    protected override void OnOpened(EventArgs e)
    {
        base.OnOpened(e);
        _countdownTimer.Start();
    }

    private void CountdownTimer_Tick(object? sender, EventArgs e)
    {
        _elapsed += 1;
        var left = _duration - (int)(_elapsed * 0.2);
        CountdownText.Text = $"{Math.Max(0, left)} 秒后关闭";
        if (left <= 0)
        {
            _countdownTimer.Stop();
            Close();
        }
    }
}
