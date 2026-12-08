using Avalonia.Controls;
using Avalonia.Markup.Xaml;
using DutyIsland.Services;

namespace DutyIsland.Views;

public partial class WelcomeWindow : Window
{
    private readonly ConfigService _config;
    private int _step = 1;
    private const int TotalSteps = 4;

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

        ShowStep(1);
    }


    private void ShowStep(int step)
    {
        _step = step;
        Step1.IsVisible = step == 1;
        Step2.IsVisible = step == 2;
        Step3.IsVisible = step == 3;
        Step4.IsVisible = step == 4;

        StepIndicator.Text = $"第 {step} 步 / 共 {TotalSteps} 步";
        BackBtn.IsVisible = step > 1;
        SkipBtn.IsVisible = step < TotalSteps;
        NextBtn.Content = step == TotalSteps ? "完成" : "下一步";

        var target = step switch
        {
            1 => Step1,
            2 => Step2,
            3 => Step3,
            _ => Step4
        };
        target.Opacity = 0;
        UiAnim.Run(TimeSpan.FromMilliseconds(250), t => target.Opacity = t, UiAnim.Ease.CubicOut);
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
