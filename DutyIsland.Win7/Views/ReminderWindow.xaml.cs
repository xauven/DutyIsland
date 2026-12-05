using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using DutyIsland.Models;
using DutyIsland.Services;

namespace DutyIsland.Views;

public partial class ReminderWindow : Window
{
    private readonly DispatcherTimer _countdownTimer;
    private readonly int _duration;
    private int _elapsed;

    public ReminderWindow(DailyDuty duty, List<string> tasks, int duration)
    {
        InitializeComponent();
        _duration = duration;

        NamesText.Text = duty.Students.Count > 0
            ? string.Join(" · ", duty.Students.Select(s => s.Name))
            : "今日暂无安排";
        TaskList.ItemsSource = tasks;

        // 定位到屏幕右下角
        var workArea = SystemParameters.WorkArea;
        Left = workArea.Right - Width - 24;
        Top = workArea.Bottom - Height - 24;

        _countdownTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(100) };
        _countdownTimer.Tick += CountdownTimer_Tick;
    }

    private void Window_Loaded(object sender, RoutedEventArgs e)
    {
        // 弹出动画：从下方弹起 + 缩放
        var slide = new DoubleAnimation(80, 0, TimeSpan.FromMilliseconds(650))
        {
            EasingFunction = new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.5 }
        };
        var scaleX = new DoubleAnimation(0.85, 1, TimeSpan.FromMilliseconds(550))
        {
            EasingFunction = new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.4 }
        };
        var scaleY = new DoubleAnimation(0.85, 1, TimeSpan.FromMilliseconds(550))
        {
            EasingFunction = new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.4 }
        };
        var fade = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(400));

        CardTranslate.BeginAnimation(TranslateTransform.YProperty, slide);
        CardScale.BeginAnimation(ScaleTransform.ScaleXProperty, scaleX);
        CardScale.BeginAnimation(ScaleTransform.ScaleYProperty, scaleY);
        Card.BeginAnimation(OpacityProperty, fade);

        // 进度条动画
        var barAnim = new DoubleAnimation(0, Width - 60, TimeSpan.FromSeconds(_duration))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseInOut }
        };
        TimeBar.BeginAnimation(WidthProperty, barAnim);

        _countdownTimer.Start();
    }

    private void CountdownTimer_Tick(object? sender, EventArgs e)
    {
        _elapsed++;
        if (_elapsed >= _duration * 10)
            CloseWithAnimation();
    }

    private void Close_Click(object sender, RoutedEventArgs e) => CloseWithAnimation();

    private void CloseWithAnimation()
    {
        _countdownTimer.Stop();
        var fade = new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(300));
        var slide = new DoubleAnimation(0, 40, TimeSpan.FromMilliseconds(300));
        fade.Completed += (_, _) => Close();
        Card.BeginAnimation(OpacityProperty, fade);
        CardTranslate.BeginAnimation(TranslateTransform.YProperty, slide);
    }
}
