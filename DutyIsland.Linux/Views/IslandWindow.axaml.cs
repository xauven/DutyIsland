using Avalonia;
using Avalonia.Controls;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using DutyIsland.Models;
using DutyIsland.Services;
using DutyIsland.ViewModels;

namespace DutyIsland.Views;

public partial class IslandWindow : Window
{
    private readonly IslandViewModel _vm;
    private readonly ConfigService _config;
    private readonly DispatcherTimer _hoverTimer;
    private bool _animationsEnabled;
    private bool _positioned;

    public IslandWindow(ConfigService config, DutyService duty, WeatherService weather)
    {
        InitializeComponent();
        _config = config;
        _vm = new IslandViewModel(config, duty, weather);
        DataContext = _vm;
        _animationsEnabled = config.Config.AnimationsEnabled;

        _config.ConfigChanged += OnConfigChanged;

        _hoverTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(120) };
        _hoverTimer.Tick += HoverTimer_Tick;
        _hoverTimer.Start();
    }


    private void OnConfigChanged()
    {
        _animationsEnabled = _config.Config.AnimationsEnabled;
        _vm.Refresh();
    }

    protected override void OnOpened(EventArgs e)
    {
        base.OnOpened(e);
        PositionAtTopCenter();
        _positioned = true;
        SizeChanged += (_, _) => Dispatcher.UIThread.Post(PositionAtTopCenter);
    }

    // 尺寸变化时重新居中（通过事件订阅，Avalonia Window 无 OnResized 虚方法）

    /// <summary>始终以屏幕中心为锚点居中，宽度变化（天气/倒计日更新）时不左右跳动</summary>
    private void PositionAtTopCenter()
    {
        var screen = Screens.Primary;
        if (screen == null) return;
        var area = screen.WorkingArea;
        Position = new PixelPoint(
            area.X + (int)((area.Width - Bounds.Width) / 2),
            area.Y + 8);
    }

    private void HoverTimer_Tick(object? sender, EventArgs e)
    {
        if (!_animationsEnabled || IslandBorder == null) return;

        // 鼠标在岛上方时降低不透明度；Avalonia 跨平台无全局鼠标坐标，
        // 用窗口自身的 IsPointerOver 属性（指针进入窗口时变淡）
        var target = IsPointerOver ? 0.35 : 1.0;
        var current = IslandBorder.Opacity;
        if (Math.Abs(current - target) > 0.02)
            IslandBorder.Opacity += Math.Sign(target - current) * 0.12;
    }
}
