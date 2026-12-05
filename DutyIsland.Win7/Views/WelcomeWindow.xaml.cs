using System.Windows;
using System.Windows.Media.Animation;
using DutyIsland.Models;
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

        // 预填当前配置
        ClassNameBox.Text = _config.Config.ClassName;
        AutoLocateCheck.IsChecked = _config.Config.WeatherAutoLocate;
        CityBox.Text = _config.Config.WeatherCity;
        CityBox.IsEnabled = !_config.Config.WeatherAutoLocate;
        AutoLocateCheck.Checked += (_, _) => CityBox.IsEnabled = false;
        AutoLocateCheck.Unchecked += (_, _) => CityBox.IsEnabled = true;

        ShowStep(1);
    }

    private void ShowStep(int step)
    {
        _step = step;
        Step1.Visibility = step == 1 ? Visibility.Visible : Visibility.Collapsed;
        Step2.Visibility = step == 2 ? Visibility.Visible : Visibility.Collapsed;
        Step3.Visibility = step == 3 ? Visibility.Visible : Visibility.Collapsed;
        Step4.Visibility = step == 4 ? Visibility.Visible : Visibility.Collapsed;

        StepIndicator.Text = $"第 {step} 步 / 共 {TotalSteps} 步";
        BackBtn.Visibility = step > 1 ? Visibility.Visible : Visibility.Collapsed;
        SkipBtn.Visibility = step == TotalSteps ? Visibility.Collapsed : Visibility.Visible;
        NextBtn.Content = step == TotalSteps ? "完成" : "下一步";

        var target = step switch
        {
            1 => Step1, 2 => Step2, 3 => Step3, _ => Step4
        };
        var fade = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(250))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
        };
        target.BeginAnimation(OpacityProperty, fade);
    }

    private void Next_Click(object sender, RoutedEventArgs e)
    {
        // 离开各步骤时保存配置
        if (_step == 2)
        {
            var name = ClassNameBox.Text.Trim();
            if (!string.IsNullOrWhiteSpace(name)) _config.Config.ClassName = name;
        }
        else if (_step == 3)
        {
            _config.Config.WeatherAutoLocate = AutoLocateCheck.IsChecked == true;
            _config.Config.WeatherCity = CityBox.Text.Trim();
        }

        if (_step < TotalSteps)
        {
            ShowStep(_step + 1);
        }
        else
        {
            Finish();
        }
    }

    private void Back_Click(object sender, RoutedEventArgs e)
    {
        if (_step > 1) ShowStep(_step - 1);
    }

    // 「跳过」与直接关闭窗口都不标记完成：
    // 未完成设置就退出软件，下次启动仍会显示向导。
    private void Skip_Click(object sender, RoutedEventArgs e) => Close();

    // 只有走完 4 步点击「完成」才写入标记，之后不再显示。
    private void Finish()
    {
        _config.Config.SetupCompleted = true;
        _config.Save();
        Close();
    }
}
