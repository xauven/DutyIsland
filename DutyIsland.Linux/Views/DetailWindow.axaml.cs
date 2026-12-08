using Avalonia;
using Avalonia.Controls;
using Avalonia.Markup.Xaml;
using Avalonia.Media;
using DutyIsland.Services;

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

        var animatedCards = new List<Control>();
        foreach (var s in dutyToday.Students)
        {
            var card = new Border
            {
                Background = new SolidColorBrush(Color.Parse("#2C2C2E")),
                CornerRadius = new CornerRadius(12),
                Padding = new Thickness(14, 8),
                Margin = new Thickness(0, 0, 8, 8),
                Child = new TextBlock { Text = s.Name, FontSize = 13, Foreground = Brushes.White }
            };
            StudentPanel.Children.Add(card);
            animatedCards.Add(card);
        }

        var cfg = _config.Config;
        for (int i = 0; i < cfg.Tasks.Count; i++)
        {
            var task = cfg.Tasks[i];
            var student = dutyToday.Students.Count > 0
                ? dutyToday.Students[i % dutyToday.Students.Count].Name : "—";

            var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("40,110,*") };
            grid.Children.Add(new TextBlock { Text = task.Icon, FontSize = 20, VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center });
            var name = new TextBlock { Text = task.Name, FontSize = 13, Foreground = new SolidColorBrush(Color.Parse("#A1A1A6")), VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center };
            Grid.SetColumn(name, 1);
            grid.Children.Add(name);
            var person = new TextBlock { Text = student, FontSize = 14, Foreground = Brushes.White, FontWeight = FontWeight.SemiBold, VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center };
            Grid.SetColumn(person, 2);
            grid.Children.Add(person);

            var card = new Border
            {
                Background = new SolidColorBrush(Color.Parse("#2C2C2E")),
                CornerRadius = new CornerRadius(14),
                Padding = new Thickness(16, 12),
                Child = grid
            };
            TaskPanel.Children.Add(card);
            animatedCards.Add(card);
        }

        var tomorrow = _duty.GetDuty(today.AddDays(1));
        TomorrowText.Text = tomorrow.Students.Count > 0 && !tomorrow.IsRestDay
            ? string.Join("、", tomorrow.Students.Select(s => s.Name))
            : "明日休息";

        for (var i = 0; i < animatedCards.Count; i++)
        {
            var card = animatedCards[i];
            card.Opacity = 0;
            var translate = new TranslateTransform { Y = 15 };
            card.RenderTransform = translate;
            UiAnim.Run(TimeSpan.FromMilliseconds(400), t =>
            {
                card.Opacity = t;
                translate.Y = UiAnim.Lerp(15, 0, t);
            }, UiAnim.Ease.CubicOut, i * 60);
        }
    }

}
