using Avalonia;
using Avalonia.Controls;
using Avalonia.Markup.Xaml;
using Avalonia.Media;
using DutyIsland.Services;

namespace DutyIsland.Views;

public partial class WelcomeWindow : Window
{
    private readonly ConfigService _config;
    private int _step = 1;
    private const int TotalSteps = 4;
    private UiAnim.Cancellable? _stepAnim;

    public WelcomeWindow(ConfigService config)
    {
        InitializeComponent();
        _config = config;

        ClassNameBox.Text = _config.Config.ClassName;
        AutoLocateCheck.IsChecked = _config.Config.WeatherAutoLocate;
        CityBox.Text = _config.Config.WeatherCity;
        CityBox.IsEnabled = !_config.Config.WeatherAutoLocate;
        AutoLocateCheck.PropertyChanged += (_, e) =>
        {
            if (e.Property.Name == "IsChecked")
                CityBox.IsEnabled = AutoLocateCheck.IsChecked != true;
        };

        Opened += (_, _) => PlayEntrance();
        ShowStep(1, animate: false);
    }

    private void PlayEntrance()
    {
        var root = Content as Control;
        if (root == null) return;
        var scale = new ScaleTransform { ScaleX = 0.972, ScaleY = 0.972 };
        root.RenderTransform = scale;
        root.RenderTransformOrigin = new RelativePoint(0.5, 0.55, RelativeUnit.Relative);
        root.Opacity = 0;
        UiAnim.Run(TimeSpan.FromMilliseconds(420), t =>
        {
            var e = UiAnim.Ease.SpringSoft(t);
            root.Opacity = Math.Min(1, t * 2.2);
            scale.ScaleX = scale.ScaleY = UiAnim.Lerp(0.972, 1, e);
        });
    }

    private void ShowStep(int step, bool animate = true)
    {
        var forward = step >= _step;
        _step = step;

        Step1.IsVisible = step == 1;
        Step2.IsVisible = step == 2;
        Step3.IsVisible = step == 3;
        Step4.IsVisible = step == 4;

        StepIndicator.Text = $"第 {step} 步 / 共 {TotalSteps} 步";
        BackBtn.IsVisible = step > 1;
        SkipBtn.IsVisible = step < TotalSteps;
        NextBtn.Content = step == TotalSteps ? "完成" : "下一步";
        UpdateProgress(step);

        var target = step switch
        {
            1 => (Control)Step1,
            2 => Step2,
            3 => Step3,
            _ => Step4
        };

        _stepAnim?.Cancel();

        var move = new TranslateTransform { X = animate ? (forward ? 34 : -34) : 0 };
        target.RenderTransform = move;
        target.Opacity = animate ? 0 : 1;

        if (!animate) return;

        _stepAnim = UiAnim.Run(TimeSpan.FromMilliseconds(380), t =>
        {
            var e = UiAnim.Ease.SpringSoft(t);
            target.Opacity = Math.Min(1, t * 2.0);
            move.X = UiAnim.Lerp(forward ? 34 : -34, 0, e);
        });
    }

    /// <summary>步骤指示条：已完成段点亮，当前段带一段更亮的高光。</summary>
    private void UpdateProgress(int step)
    {
        var bars = new[] { Prog1, Prog2, Prog3, Prog4 };
        var done = new SolidColorBrush(Color.Parse("#4F79D8"));
        var current = new SolidColorBrush(Color.Parse("#7FA9FF"));
        var idle = new SolidColorBrush(Color.Parse("#33333A"));

        for (var i = 0; i < bars.Length; i++)
        {
            var index = i + 1;
            bars[i].Background = index < step ? done : index == step ? current : idle;
            if (index <= step)
            {
                var target = bars[i];
                target.Opacity = 0.45;
                UiAnim.Run(TimeSpan.FromMilliseconds(260),
                    t => target.Opacity = UiAnim.Lerp(0.45, 1, t), UiAnim.Ease.CubicOut);
            }
        }
    }

    private void Next_Click(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (_step == 2)
        {
            var name = ClassNameBox.Text?.Trim() ?? string.Empty;
            if (!string.IsNullOrWhiteSpace(name)) _config.Config.ClassName = name;
        }
        else if (_step == 3)
        {
            _config.Config.WeatherAutoLocate = AutoLocateCheck.IsChecked == true;
            _config.Config.WeatherCity = CityBox.Text?.Trim() ?? string.Empty;
        }

        if (_step < TotalSteps) ShowStep(_step + 1);
        else Finish();
    }

    private void Back_Click(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (_step > 1) ShowStep(_step - 1);
    }

    // 跳过或直接关闭都不标记完成，下次启动仍显示向导
    private void Skip_Click(object? sender, Avalonia.Interactivity.RoutedEventArgs e) => Close();

    private void Finish()
    {
        _config.Config.SetupCompleted = true;
        _config.Save();
        Close();
    }
}
