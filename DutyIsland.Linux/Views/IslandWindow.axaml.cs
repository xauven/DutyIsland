using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Avalonia.Controls.Shapes;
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

    private UiAnim.Cancellable? _enterAnim;
    private DispatcherTimer? _topGuard;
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

        _appliedW = Math.Clamp(config.Config.EffectiveWidthScale, 0.6, 2.0);
        _appliedH = Math.Clamp(config.Config.EffectiveHeightScale, 0.7, 2.0);
        ApplyScale();
        HookInteractions();
        _vm.PropertyChanged += OnVmPropertyChanged;
        _config.ConfigChanged += OnConfigChanged;
    }

    // ---------------------------------------------------------------- 交互
    /// <summary>
    /// 鼠标点击接入点。之前"点不动"的根因有两个：
    /// 1) X11 下输入形状被裁到圆角矩形，但窗口高度比岛大，点偏一点就落空；
    /// 2) 只监听了 Border 的 PointerEntered，没有 PointerPressed。
    /// 现在整岛、每个 pill 都是 Hand 光标并直接响应 PointerReleased。
    /// </summary>
    private void HookInteractions()
    {
        IslandBorder.PointerEntered += (_, _) => _hovering = true;
        IslandBorder.PointerExited += (_, _) => _hovering = false;

        // 整岛左键 → 详情
        IslandBorder.PointerReleased += (_, e) =>
        {
            if (e.GetCurrentPoint(IslandBorder).Properties.PointerUpdateKind != PointerUpdateKind.LeftButtonReleased)
                return;
            OnIslandClicked(e.Source);
        };

        // 时间块 → 设置
        TimePill.PointerReleased += (_, e) =>
        {
            e.Handled = true;
            App.OpenSettings();
        };

        MorePill.PointerReleased += (_, e) =>
        {
            e.Handled = true;
            if (IslandBorder.ContextMenu is { } menu)
            {
                menu.PlacementTarget = MorePill;
                menu.Open(MorePill);
            }
        };

        MenuDetail.Click += (_, _) => App.OpenDetail();
        MenuReminder.Click += (_, _) => App.ShowReminder();
        MenuSettings.Click += (_, _) => App.OpenSettings();
        MenuHide.Click += (_, _) => Hide();
        MenuExit.Click += (_, _) => App.RequestExit();
    }

    private void OnIslandClicked(object? source)
    {
        // 点到值日项：定位到该人，并打开详情
        var border = (source as Visual)?.FindAncestorOfType<Border>();
        if (border?.DataContext is DutyCard card && !string.IsNullOrEmpty(card.StudentName))
        {
            for (var i = 0; i < _vm.Cards.Count; i++)
                _vm.Cards[i].IsCurrent = ReferenceEquals(_vm.Cards[i], card);
        }
        App.OpenDetail();
    }

    // ---------------------------------------------------------------- 比例
    /// <summary>
    /// 整岛尺寸/字号按比例一次性算出（不再用 Transform），
    /// 这样窗口测量出的尺寸、X11 输入形状、实际像素三者永远一致——
    /// 之前左右被裁、点击偏移都是因为 Transform 不参与测量。
    /// </summary>
    private void ApplyScale()
    {
        var kw = Math.Clamp(_config.Config.EffectiveWidthScale, 0.6, 2.0);
        var kh = Math.Clamp(_config.Config.EffectiveHeightScale, 0.7, 2.0);

        // 高度方向：整体高度、圆角、字号、行内高度一起变
        IslandBorder.Height = Math.Round(32 * kh);
        IslandBorder.CornerRadius = new CornerRadius(Math.Round(16 * kh));
        IslandBorder.Padding = new Thickness(Math.Round(5 * kw), 0, Math.Round(5 * kw), 0);

        // 宽度方向：单元格的左右内边距单独拉宽/收窄，不动字号
        foreach (var cell in IslandBorder.GetVisualDescendants().OfType<Border>())
        {
            if (!cell.Classes.Contains("cell")) continue;
            var pad = cell.Classes.Contains("tight") ? 6.0 : 8.0;
            cell.Padding = new Thickness(Math.Round(pad * kw), 0, Math.Round(pad * kw), 0);
            cell.Height = Math.Round(26 * kh);
            cell.CornerRadius = new CornerRadius(Math.Round(7 * kh));
        }

        foreach (var tb in IslandBorder.GetVisualDescendants().OfType<TextBlock>())
        {
            var baseSize = tb.Classes.Contains("tiny") ? 14.0 : 12.0;
            tb.FontSize = Math.Round(baseSize * kh * 2) / 2;
            // 宽高比差得多时，用字距微调让文字不显得过挤
            var ratio = kw / kh;
            tb.FontStretch = FontStretch.Normal;
            tb.LetterSpacing = Math.Max(0, Math.Round((ratio - 1) * 3, 1));
        }

        foreach (var sep in IslandBorder.GetVisualDescendants().OfType<Rectangle>())
        {
            if (!sep.Classes.Contains("sep")) continue;
            sep.Height = Math.Round(12 * kh);
            sep.Margin = new Thickness(Math.Round(3 * kw), 0, Math.Round(3 * kw), 0);
        }

        // 模板生成的单元格在首次布局后才存在，再补一遍
        Dispatcher.UIThread.Post(() =>
        {
            foreach (var cell in IslandBorder.GetVisualDescendants().OfType<Border>())
            {
                if (!cell.Classes.Contains("cell")) continue;
                var pad = cell.Classes.Contains("tight") ? 6.0 : 8.0;
                cell.Padding = new Thickness(Math.Round(pad * kw), 0, Math.Round(pad * kw), 0);
                cell.Height = Math.Round(26 * kh);
                cell.CornerRadius = new CornerRadius(Math.Round(7 * kh));
            }
            foreach (var tb in IslandBorder.GetVisualDescendants().OfType<TextBlock>())
            {
                var baseSize = tb.Classes.Contains("tiny") ? 14.0 : 12.0;
                tb.FontSize = Math.Round(baseSize * kh * 2) / 2;
            }
            PositionAtTopCenter();
            ApplyRoundedShape();
        }, DispatcherPriority.Background);
    }

    // ---------------------------------------------------------------- 状态
    private void OnVmPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        // 天气文案变化时同步换色（晴/雨/雪/霾各一档，整体仍在灰蓝体系内）
        if (e.PropertyName == nameof(IslandViewModel.WeatherText))
        {
            WeatherText.Foreground = new SolidColorBrush(WeatherColor(_vm.WeatherText));
        }
    }

    /// <summary>按天气关键字取一个低饱和颜色，保持灰蓝基调，只在需要时轻微提示。</summary>
    private static Color WeatherColor(string text)
    {
        if (string.IsNullOrEmpty(text)) return Color.Parse("#8B8D94");
        if (text.Contains('晴')) return Color.Parse("#E0BE76");
        if (text.Contains("雷") || text.Contains("暴")) return Color.Parse("#C98B8B");
        if (text.Contains("雨")) return Color.Parse("#7FB3D5");
        if (text.Contains("雪") || text.Contains("冰")) return Color.Parse("#BFD6E8");
        if (text.Contains("雾") || text.Contains("霾") || text.Contains("沙")) return Color.Parse("#A9A7A0");
        if (text.Contains("云") || text.Contains("阴")) return Color.Parse("#9BA6B5");
        return Color.Parse("#8B8D94");
    }

    private double _appliedW = -1;
    private double _appliedH = -1;

    private void OnConfigChanged()
    {
        _animationsEnabled = _config.Config.AnimationsEnabled;
        _vm.Refresh();

        var tw = Math.Clamp(_config.Config.EffectiveWidthScale, 0.6, 2.0);
        var th = Math.Clamp(_config.Config.EffectiveHeightScale, 0.7, 2.0);
        if (Math.Abs(tw - _appliedW) > 0.001 || Math.Abs(th - _appliedH) > 0.001)
        {
            _appliedW = tw;
            _appliedH = th;
            ApplyScale();
        }

        if (!_animationsEnabled)
        {
            _enterAnim?.Cancel();
            IslandBorder.Opacity = 1;
            _translate.Y = 0;
            _scale.ScaleX = _scale.ScaleY = 1;
        }
    }

    protected override void OnOpened(EventArgs e)
    {
        base.OnOpened(e);
        PositionAtTopCenter();
        ApplyRoundedShape();

        IslandBorder.PropertyChanged += (_, args) =>
        {
            if (args.Property?.Name == nameof(Bounds))
                Dispatcher.UIThread.Post(() =>
                {
                    PositionAtTopCenter();
                    ApplyRoundedShape();
                }, DispatcherPriority.Background);
        };
        SizeChanged += (_, _) => Dispatcher.UIThread.Post(() =>
        {
            PositionAtTopCenter();
            ApplyRoundedShape();
        }, DispatcherPriority.Background);
        Dispatcher.UIThread.Post(() => { PositionAtTopCenter(); ApplyRoundedShape(); }, DispatcherPriority.Loaded);

        ApplyTransparencyFallback();
        StartTopmostGuard();

        if (_animationsEnabled) PlayEntranceAnimation();
    }

    protected override void OnClosed(EventArgs e)
    {
        if (_topGuard != null) { _topGuard.Stop(); _topGuard = null; }
        _enterAnim?.Cancel();
        base.OnClosed(e);
    }

    /// <summary>没有合成器的桌面（部分麒麟默认会话 / WSLg）拿不到真透明，给一个纯深底避免白框。</summary>
    private void ApplyTransparencyFallback()
    {
        try
        {
            if (ActualTransparencyLevel != WindowTransparencyLevel.None) return;
            Background = new SolidColorBrush(Color.Parse("#15161A"));
        }
        catch { }
    }

    /// <summary>窗管偶尔会丢掉 ABOVE，定期校准一次（只有真丢了才重设，不闪烁）。</summary>
    private void StartTopmostGuard()
    {
        if (_topGuard != null) return;
        _topGuard = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
        _topGuard.Tick += (_, _) =>
        {
            if (!Topmost) Topmost = true;
            if (!IsVisible) return;
        };
        _topGuard.Start();
    }

    private void PositionAtTopCenter()
    {
        var screen = Screens.ScreenFromWindow(this) ?? Screens.Primary;
        if (screen == null) return;
        var area = screen.WorkingArea;
        var scale = RenderScaling;
        var w = Bounds.Width * scale;
        var h = Bounds.Height * scale;
        var margin = (int)(6 * scale);
        Position = new PixelPoint(
            area.X + Math.Max(0, (int)((area.Width - w) / 2)),
            area.Y + margin);
        _ = h;
    }

    /// <summary>
    /// X11 输入/可见形状：直接对整窗做圆角矩形。
    /// 之前用内层 Border 的 Bounds 再乘缩放手算，坐标和实际渲染位置对不上，
    /// 导致输入区域整体偏移——这就是"点很多次才点中"的真正原因。
    /// 窗口本身已经是 SizeToContent 贴合岛尺寸，裁整窗必然对齐。
    /// </summary>
    private void ApplyRoundedShape()
    {
        var handle = TryGetPlatformHandle()?.Handle ?? IntPtr.Zero;
        if (handle == IntPtr.Zero) return;

        var scale = RenderScaling;
        var w = (int)Math.Ceiling(Bounds.Width * scale) + 1;
        var h = (int)Math.Ceiling(Bounds.Height * scale) + 1;
        if (w <= 0 || h <= 0) return;

        var radius = (int)Math.Round(16 * Math.Clamp(_config.Config.EffectiveHeightScale, 0.7, 2.0) * scale);
        ClickThroughHelper.SetRoundedShape(handle, 0, 0, w, h, radius);
    }

    /// <summary>入场：只做一次短促的淡入下移，不做弹跳。</summary>
    private void PlayEntranceAnimation()
    {
        IslandBorder.Opacity = 0;
        _translate.Y = -10;
        _enterAnim = UiAnim.Run(TimeSpan.FromMilliseconds(260), t =>
        {
            IslandBorder.Opacity = t;
            _translate.Y = UiAnim.Lerp(-10, 0, t);
        }, UiAnim.Ease.CubicOut);
    }
}
