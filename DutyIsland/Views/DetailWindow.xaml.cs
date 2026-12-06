using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using DutyIsland.Models;
using DutyIsland.Services;
using Color = System.Windows.Media.Color;

namespace DutyIsland.Views;

public partial class DetailWindow : Window
{
    private readonly DutyService _duty;
    private readonly ConfigService _config;

    public DetailWindow(ConfigService config, DutyService duty)
    {
        InitializeComponent();
        _config = config;
        _duty = duty;

        var today = DateTime.Today;
        DateText.Text = today.ToString("yyyy年M月d日 dddd", new System.Globalization.CultureInfo("zh-CN"));
        var dutyToday = _duty.GetDuty(today);
        if (_config.Config.UseGroups && !string.IsNullOrEmpty(dutyToday.GroupName))
            DateText.Text += $"  ·  {dutyToday.GroupName}";
        var cfg = _config.Config;

        // 值日生头像
        foreach (var s in dutyToday.Students)
        {
            var border = new Border
            {
                Background = new SolidColorBrush(Color.FromRgb(0x2C, 0x2C, 0x2E)),
                CornerRadius = new CornerRadius(12),
                Padding = new Thickness(14, 8, 14, 8),
                Margin = new Thickness(0, 0, 8, 8)
            };
            border.Child = new TextBlock
            {
                Text = s.Name,
                FontSize = 13,
                Foreground = new SolidColorBrush(Colors.White)
            };
            StudentPanel.Children.Add(border);
        }

        // 任务分配
        for (int i = 0; i < cfg.Tasks.Count; i++)
        {
            var task = cfg.Tasks[i];
            var student = dutyToday.Students.Count > 0
                ? dutyToday.Students[i % dutyToday.Students.Count].Name
                : "—";

            var card = new Border
            {
                Background = new SolidColorBrush(Color.FromRgb(0x2C, 0x2C, 0x2E)),
                CornerRadius = new CornerRadius(14),
                Padding = new Thickness(16, 12, 16, 12),
                Margin = new Thickness(0, 0, 0, 8),
                Opacity = 0
            };
            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(40) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(90) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var icon = new TextBlock { Text = task.Icon, FontSize = 20, VerticalAlignment = VerticalAlignment.Center };
            Grid.SetColumn(icon, 0);
            grid.Children.Add(icon);

            var name = new TextBlock
            {
                Text = task.Name, FontSize = 13, Foreground = new SolidColorBrush(Color.FromRgb(0xA1, 0xA1, 0xA6)),
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(name, 1);
            grid.Children.Add(name);

            var person = new TextBlock
            {
                Text = student, FontSize = 14, Foreground = new SolidColorBrush(Colors.White),
                FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(person, 2);
            grid.Children.Add(person);

            card.Child = grid;
            TaskPanel.Children.Add(card);
        }

        // 明日预览
        var tomorrow = _duty.GetDuty(today.AddDays(1));
        TomorrowText.Text = tomorrow.Students.Count > 0 && !tomorrow.IsRestDay
            ? string.Join("、", tomorrow.Students.Select(s => s.Name))
            : "明日休息";
    }

    private void Window_Loaded(object sender, RoutedEventArgs e)
    {
        if (!_config.Config.AnimationsEnabled) return;

        // 卡片逐个入场动画
        int index = 0;
        foreach (var child in StudentPanel.Children)
            AnimateCard(child as UIElement, index++ * 60);
        foreach (var child in TaskPanel.Children)
            AnimateCard(child as UIElement, index++ * 60);
        AnimateCard(TomorrowCard, index * 60);
    }

    private void AnimateCard(UIElement? element, int delayMs)
    {
        if (element == null) return;
        var fade = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(400))
        {
            BeginTime = TimeSpan.FromMilliseconds(delayMs),
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
        };
        var slide = new DoubleAnimation(15, 0, TimeSpan.FromMilliseconds(400))
        {
            BeginTime = TimeSpan.FromMilliseconds(delayMs),
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
        };

        element.Opacity = 0;
        element.BeginAnimation(OpacityProperty, fade);

        var transform = new TranslateTransform();
        element.RenderTransform = transform;
        transform.BeginAnimation(TranslateTransform.YProperty, slide);
    }
}
