using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using DutyIsland.Services;
using DutyIsland.ViewModels;
using Point = System.Windows.Point;

namespace DutyIsland.Views;

public partial class IslandWindow : Window
{
    private readonly IslandViewModel _vm;
    private readonly ConfigService _config;
    private readonly DispatcherTimer _hoverTimer;
    private bool _animationsEnabled;

    public IslandWindow(ConfigService config, DutyService duty, WeatherService weather)
    {
        InitializeComponent();
        _config = config;
        _vm = new IslandViewModel(config, duty, weather);
        DataContext = _vm;
        _animationsEnabled = config.Config.AnimationsEnabled;

        _config.ConfigChanged += OnConfigChanged;

        _hoverTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(100) };
        _hoverTimer.Tick += HoverTimer_Tick;
        _hoverTimer.Start();
    }

    private void OnConfigChanged()
    {
        _animationsEnabled = _config.Config.AnimationsEnabled;
        _vm.Refresh();
    }

    private void Window_Loaded(object sender, RoutedEventArgs e)
    {
        PositionAtTopCenter();
        SizeChanged += (_, _) => PositionAtTopCenter();

        if (_animationsEnabled)
        {
            PlayEntranceAnimation();
            PlayChipEntrance();
        }
    }

    /// <summary>入场动画：从上方滑入 + 淡入 + 轻微缩放</summary>
    private void PlayEntranceAnimation()
    {
        var slide = new DoubleAnimation(-70, 0, TimeSpan.FromMilliseconds(700))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
        };
        var fade = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(700))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
        };
        var scaleX = new DoubleAnimation(0.85, 1, TimeSpan.FromMilliseconds(700))
        {
            EasingFunction = new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.4 }
        };
        var scaleY = new DoubleAnimation(0.85, 1, TimeSpan.FromMilliseconds(700))
        {
            EasingFunction = new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.4 }
        };

        IslandTranslate.BeginAnimation(TranslateTransform.YProperty, slide);
        IslandBorder.BeginAnimation(OpacityProperty, fade);
        IslandScale.BeginAnimation(ScaleTransform.ScaleXProperty, scaleX);
        IslandScale.BeginAnimation(ScaleTransform.ScaleYProperty, scaleY);
    }

    /// <summary>组件依次入场动画（错开时间）</summary>
    private void PlayChipEntrance()
    {
        var chips = FindVisualChildren<Border>(IslandBorder)
            .Where(b => b.CornerRadius.TopLeft == 16)
            .ToList();

        for (int i = 0; i < chips.Count; i++)
        {
            var chip = chips[i];
            var scale = chip.RenderTransform as ScaleTransform ?? new ScaleTransform();
            chip.RenderTransform = scale;
            chip.RenderTransformOrigin = new Point(0.5, 0.5);

            var fade = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(450))
            {
                BeginTime = TimeSpan.FromMilliseconds(200 + i * 80),
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
            };
            var sx = new DoubleAnimation(0.7, 1, TimeSpan.FromMilliseconds(450))
            {
                BeginTime = TimeSpan.FromMilliseconds(200 + i * 80),
                EasingFunction = new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.5 }
            };
            var sy = new DoubleAnimation(0.7, 1, TimeSpan.FromMilliseconds(450))
            {
                BeginTime = TimeSpan.FromMilliseconds(200 + i * 80),
                EasingFunction = new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.5 }
            };

            chip.BeginAnimation(OpacityProperty, fade);
            scale.BeginAnimation(ScaleTransform.ScaleXProperty, sx);
            scale.BeginAnimation(ScaleTransform.ScaleYProperty, sy);
        }
    }

    private static IEnumerable<T> FindVisualChildren<T>(DependencyObject parent) where T : DependencyObject
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            if (child is T t) yield return t;
            foreach (var sub in FindVisualChildren<T>(child)) yield return sub;
        }
    }

    private void PositionAtTopCenter()
    {
        var workArea = SystemParameters.WorkArea;
        // 始终以屏幕中心为锚点重新居中，宽度变化（天气/倒计日更新）时不会左右跳动
        Left = (SystemParameters.PrimaryScreenWidth - ActualWidth) / 2;
        Top = workArea.Top + 8;
    }

    private void HoverTimer_Tick(object? sender, EventArgs e)
    {
        var mouse = System.Windows.Forms.Cursor.Position;
        var left = (int)Left;
        var top = (int)Top;
        var right = left + (int)ActualWidth;
        var bottom = top + (int)ActualHeight;
        var inside = mouse.X >= left && mouse.X <= right && mouse.Y >= top && mouse.Y <= bottom;

        // 平滑透明度过渡（用动画而非直接赋值）
        var targetOpacity = inside ? 0.3 : 1.0;
        var current = IslandBorder.Opacity;
        if (Math.Abs(current - targetOpacity) > 0.02)
        {
            var anim = new DoubleAnimation(targetOpacity, TimeSpan.FromMilliseconds(200))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
            };
            IslandBorder.BeginAnimation(OpacityProperty, anim);
        }
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        var hwnd = new WindowInteropHelper(this).Handle;
        var extendedStyle = GetWindowLong(hwnd, GWL_EXSTYLE);
        SetWindowLong(hwnd, GWL_EXSTYLE, extendedStyle | WS_EX_TRANSPARENT);
    }

    private const int GWL_EXSTYLE = -20;
    private const int WS_EX_TRANSPARENT = 0x00000020;

    [DllImport("user32.dll")]
    private static extern int GetWindowLong(IntPtr hwnd, int index);

    [DllImport("user32.dll")]
    private static extern int SetWindowLong(IntPtr hwnd, int index, int newStyle);
}
