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
                Background = new SolidColorBrush(Color.Parse("#303036")),
                CornerRadius = new CornerRadius(12),
                Padding = new Thickness(14, 8),
                Margin = new Thickness(0, 0, 8, 8),
                BorderThickness = new Thickness(1),
                BorderBrush = new SolidColorBrush(Color.Parse("#22FFFFFF")),
                Child = new TextBlock { Text = s.Name, FontSize = 13, Foreground = Brushes.White }
            };
            card.Classes.Add("student-chip");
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
            var iconText = new TextBlock
            {
                Text = string.IsNullOrWhiteSpace(task.Icon) ? "·" : task.Icon,
                FontSize = 18,
                Width = 30,
                TextAlignment = Avalonia.Media.TextAlignment.Left,
                VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center
            };
            grid.Children.Add(iconText);
            var name = new TextBlock { Text = task.Name, FontSize = 13, Foreground = new SolidColorBrush(Color.Parse("#A1A1A6")), VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center };
            Grid.SetColumn(name, 1);
            grid.Children.Add(name);
            var person = new TextBlock { Text = student, FontSize = 14, Foreground = Brushes.White, FontWeight = FontWeight.SemiBold, VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center };
            Grid.SetColumn(person, 2);
            grid.Children.Add(person);

            var card = new Border
            {
                Background = new SolidColorBrush(Color.Parse("#2C2C31")),
                CornerRadius = new CornerRadius(14),
                Padding = new Thickness(16, 12),
                BorderThickness = new Thickness(1),
                BorderBrush = new SolidColorBrush(Color.Parse("#1AFFFFFF")),
                Child = grid
            };
            TaskPanel.Children.Add(card);
            animatedCards.Add(card);
        }

        var tomorrow = _duty.GetDuty(today.AddDays(1));
        TomorrowText.Text = tomorrow.Students.Count > 0 && !tomorrow.IsRestDay
            ? string.Join("、", tomorrow.Students.Select(s => s.Name))
            : "明日休息";

        // 标题区先落位，卡片随后错峰上浮
        HeaderBlock.Opacity = 0;
        UiAnim.Run(TimeSpan.FromMilliseconds(320), t => HeaderBlock.Opacity = t, UiAnim.Ease.CubicOut);

        for (var i = 0; i < animatedCards.Count; i++)
        {
            var card = animatedCards[i];
            card.Opacity = 0;
            var translate = new TranslateTransform { Y = 18 };
            card.RenderTransform = translate;
            UiAnim.Run(TimeSpan.FromMilliseconds(460), t =>
            {
                card.Opacity = Math.Min(1, t * 1.6);
                translate.Y = UiAnim.Lerp(18, 0, t);
            }, UiAnim.Ease.SpringSoft, i * 55);
        }

        TomorrowCard.Opacity = 0;
        var tomorrowShift = new TranslateTransform { Y = 14 };
        TomorrowCard.RenderTransform = tomorrowShift;
        UiAnim.Run(TimeSpan.FromMilliseconds(480), t =>
        {
            TomorrowCard.Opacity = Math.Min(1, t * 1.6);
            tomorrowShift.Y = UiAnim.Lerp(14, 0, t);
        }, UiAnim.Ease.SpringSoft, animatedCards.Count * 55 + 40);
    }

}
