using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using Avalonia.Media;
using DutyIsland.Services;
using DutyIsland.ViewModels;

namespace DutyIsland.Views;

public partial class SettingsWindow : Window
{
    private readonly StackPanel[] _pages;
    private UiAnim.Cancellable? _pageAnim;

    public SettingsWindow(ConfigService config, WeatherService weather)
    {
        InitializeComponent();
        DataContext = new SettingsViewModel(config, weather);

        _pages = new[] { PageBasic, PageStudents, PageGroups, PageTasks, PageWeather, PageReminder, PageAbout };
        NavList.SelectionChanged += (_, _) => ShowPage(NavList.SelectedIndex);

        Opened += (_, _) => PlayWindowEntrance();

        ShowPage(0, animate: false);
    }

    /// <summary>窗口整体：从 0.97 轻微放大 + 淡入，避免生硬弹出。</summary>
    private void PlayWindowEntrance()
    {
        var root = Content as Control;
        if (root == null) return;
        var scale = new ScaleTransform { ScaleX = 0.975, ScaleY = 0.975 };
        root.RenderTransform = scale;
        root.RenderTransformOrigin = new RelativePoint(0.5, 0.5, RelativeUnit.Relative);
        root.Opacity = 0;

        UiAnim.Run(TimeSpan.FromMilliseconds(320), t =>
        {
            var e = UiAnim.Ease.CubicOut(t);
            root.Opacity = Math.Min(1, t * 2.4);
            scale.ScaleX = scale.ScaleY = UiAnim.Lerp(0.975, 1, e);
        });
    }

    private void ShowPage(int index, bool animate = true)
    {
        if (index < 0 || index >= _pages.Length) return;

        for (var i = 0; i < _pages.Length; i++)
            _pages[i].IsVisible = i == index;

        var page = _pages[index];
        _pageAnim?.Cancel();

        var move = new TranslateTransform { Y = animate ? 16 : 0 };
        page.RenderTransform = move;
        page.Opacity = animate ? 0 : 1;

        if (!animate) return;

        _pageAnim = UiAnim.Run(TimeSpan.FromMilliseconds(320), t =>
        {
            var e = UiAnim.Ease.SpringSoft(t);
            page.Opacity = Math.Min(1, t * 2.2);
            move.Y = UiAnim.Lerp(16, 0, e);
        });

        // 内容块错峰浮现，让切换有"层次"而不是整体一块出现
        var children = page.Children.Take(7).ToList();
        for (var i = 0; i < children.Count; i++)
        {
            var child = children[i];
            var childMove = new TranslateTransform { X = 10 };
            child.RenderTransform = childMove;
            child.Opacity = 0;
            UiAnim.Run(TimeSpan.FromMilliseconds(360), t =>
            {
                var e = UiAnim.Ease.CubicOut(t);
                child.Opacity = Math.Min(1, t * 2.6);
                childMove.X = UiAnim.Lerp(10, 0, e);
            }, null, 40 + i * 32);
        }
    }

    private void OnStudentKey(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        if (DataContext is SettingsViewModel vm && !string.IsNullOrWhiteSpace(vm.NewStudentName))
            vm.AddStudentCommand.Execute(null);
        e.Handled = true;
    }
}
