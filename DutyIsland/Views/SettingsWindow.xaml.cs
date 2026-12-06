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
    private StackPanel? _currentPage;

    public SettingsWindow(ConfigService config, WeatherService? weather = null)
    {
        InitializeComponent();
        _weather = weather;
        _vm = new SettingsViewModel(config, weather);
        DataContext = _vm;
        _currentPage = PageBasic;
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
}
