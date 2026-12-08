using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using DutyIsland.Services;
using DutyIsland.ViewModels;

namespace DutyIsland.Views;

public partial class SettingsWindow : Window
{
    private readonly StackPanel[] _pages;

    public SettingsWindow(ConfigService config, WeatherService weather)
    {
        InitializeComponent();
        DataContext = new SettingsViewModel(config, weather);

        _pages = new[] { PageBasic, PageStudents, PageGroups, PageTasks, PageWeather, PageReminder, PageAbout };
        NavList.SelectionChanged += (_, _) => ShowPage(NavList.SelectedIndex);
        ShowPage(0);
    }


    private void ShowPage(int index)
    {
        for (var i = 0; i < _pages.Length; i++)
            _pages[i].IsVisible = i == index;

        var page = _pages[index];
        page.Opacity = 0;
        UiAnim.Run(TimeSpan.FromMilliseconds(220), t =>
        {
            page.Opacity = t;
            page.Margin = new Thickness(0, 12 * (1 - t), 0, 0);
        }, UiAnim.Ease.CubicOut);
    }

    private void OnStudentKey(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        if (DataContext is SettingsViewModel vm && !string.IsNullOrWhiteSpace(vm.NewStudentName))
            vm.AddStudentCommand.Execute(null);
        e.Handled = true;
    }
}
