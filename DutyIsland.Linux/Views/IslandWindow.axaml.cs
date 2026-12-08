using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Markup.Xaml;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Threading;
using Avalonia.VisualTree;
using DutyIsland.Models;
using DutyIsland.Services;
using DutyIsland.ViewModels;

namespace DutyIsland.Views;

public partial class IslandWindow : Window
{
    private readonly IslandViewModel _vm;
    private readonly ConfigService _config;
    private bool _animationsEnabled;
    private readonly ScaleTransform _scale = new() { ScaleX = 1, ScaleY = 1 };
    private readonly TranslateTransform _translate = new() { Y = 0 };
    private bool _hovering;

    public IslandWindow(ConfigService config, DutyService duty, WeatherService weather)
    {
        InitializeComponent();
        _config = config;
        _vm = new IslandViewModel(config, duty, weather);
        DataContext = _vm;
        _animationsEnabled = config.Config.AnimationsEnabled;

        IslandBorder.RenderTransform = new TransformGroup { Children = { _scale, _translate } };
        IslandBorder.RenderTransformOrigin = new RelativePoint(0.5, 0.5, RelativeUnit.Relative);
        IslandBorder.PointerEntered += (_, _) => SetHover(true);
        IslandBorder.PointerExited += (_, _) => SetHover(false);

        _config.ConfigChanged += OnConfigChanged;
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
        ApplyRoundedShape();
        SizeChanged += (_, _) =>
        {
            PositionAtTopCenter();
            ApplyRoundedShape();
        };
        IslandBorder.PropertyChanged += (_, args) =>
        {
            if (args.Property?.Name == nameof(Bounds))
                Dispatcher.UIThread.Post(ApplyRoundedShape);
        };

        // 布局稳定后再校准一次，避免刚启动时拿到 0 尺寸
        Dispatcher.UIThread.Post(() =>
        {
            PositionAtTopCenter();
            ApplyRoundedShape();
        }, DispatcherPriority.Loaded);

        if (_animationsEnabled)
        {
            PlayEntranceAnimation();
            PlayChipEntrance();
        }
    }

    /// <summary>始终以屏幕中心为锚点居中；物理像素换算，兼容高 DPI</summary>
    private void PositionAtTopCenter()
    {
        var screen = Screens.ScreenFromWindow(this) ?? Screens.Primary;
        if (screen == null) return;
        var area = screen.WorkingArea;
        var scale = RenderScaling;
        var w = Bounds.Width * scale;
        var h = Bounds.Height * scale;
        Position = new PixelPoint(
            area.X + (int)((area.Width - w) / 2),
            area.Y + 8);
    }

    /// <summary>
    /// X11 下把窗口裁成灵动岛的圆角矩形：窗口方形背景消失，圆角外鼠标穿透。
    /// Wayland 上 P/Invoke 失败时静默跳过，窗口仍然是透明背景。
    /// </summary>
    private void ApplyRoundedShape()
    {
        var handle = TryGetPlatformHandle()?.Handle ?? IntPtr.Zero;
        if (handle == IntPtr.Zero) return;

        var b = IslandBorder.Bounds;
        if (b.Width <= 0 || b.Height <= 0) return;
        var scale = RenderScaling;
        var x = (int)(b.X * scale);
        var y = (int)(b.Y * scale);
        var w = (int)(b.Width * scale);
        var h = (int)(b.Height * scale);
        ClickThroughHelper.SetRoundedShape(handle, x, y, w, h, (int)(25 * scale));
    }

    /// <summary>入场动画：从上方滑入 + 淡入 + 轻微缩放</summary>
    private void PlayEntranceAnimation()
    {
        IslandBorder.Opacity = 0;
        _translate.Y = -70;
        _scale.ScaleX = _scale.ScaleY = 0.85;

        UiAnim.Run(TimeSpan.FromMilliseconds(700), t =>
        {
            IslandBorder.Opacity = UiAnim.Lerp(0, 1, t);
            _translate.Y = UiAnim.Lerp(-70, 0, t);
            var s = UiAnim.Lerp(0.85, 1, t);
            _scale.ScaleX = _scale.ScaleY = s;
        }, UiAnim.Ease.CubicOut);
    }

    /// <summary>组件依次入场动画（错开时间）</summary>
    private void PlayChipEntrance()
    {
        var chips = IslandBorder.GetVisualDescendants()
            .OfType<Border>()
            .Where(b => b.Classes.Contains("chip") || b.Classes.Contains("duty-item"))
            .ToList();

        for (var i = 0; i < chips.Count; i++)
        {
            var chip = chips[i];
            var scale = new ScaleTransform { ScaleX = 0.7, ScaleY = 0.7 };
            chip.RenderTransform = scale;
            chip.RenderTransformOrigin = new RelativePoint(0.5, 0.5, RelativeUnit.Relative);
            chip.Opacity = 0;

            UiAnim.Run(TimeSpan.FromMilliseconds(450), t =>
            {
                chip.Opacity = UiAnim.Lerp(0, 1, t);
                var s = UiAnim.Lerp(0.7, 1, t);
                scale.ScaleX = scale.ScaleY = s;
            }, UiAnim.Ease.BackOut(0.5), 200 + i * 80);
        }
    }

    private void SetHover(bool hovering)
    {
        if (!_animationsEnabled || _hovering == hovering) return;
        _hovering = hovering;
        var from = IslandBorder.Opacity;
        var to = hovering ? 0.3 : 1.0;
        UiAnim.Run(TimeSpan.FromMilliseconds(220),
            t => IslandBorder.Opacity = UiAnim.Lerp(from, to, t),
            UiAnim.Ease.CubicOut);
    }
}
