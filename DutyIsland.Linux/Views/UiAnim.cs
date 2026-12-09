using Avalonia.Threading;

namespace DutyIsland.Views;

/// <summary>
/// 轻量补间动画引擎。
/// 用 DispatcherTimer（Render 优先级）逐帧推进，不依赖 Avalonia 各版本 Animation API 差异，
/// 在 X11 / Wayland / 高 DPI / ARM 软渲染下表现一致。
/// </summary>
internal static class UiAnim
{
    private const int FrameMs = 16;

    /// <summary>开启一个补间；返回的对象可取消。回调始终在 UI 线程触发，最后一帧一定以 1.0 结束。</summary>
    public static Cancellable Run(TimeSpan duration, Action<double> apply, Func<double, double>? ease = null, int delayMs = 0)
    {
        var token = new Cancellable();
        var total = Math.Max(1.0, duration.TotalMilliseconds);
        var sw = System.Diagnostics.Stopwatch.StartNew();
        DispatcherTimer? timer = null;

        void Step()
        {
            if (token.IsCancelled)
            {
                timer?.Stop();
                return;
            }

            var elapsed = sw.Elapsed.TotalMilliseconds - delayMs;
            if (elapsed < 0) return;

            var raw = Math.Min(1.0, elapsed / total);
            var value = ease == null ? raw : ease(raw);
            try { apply(value); }
            catch { token.Cancel(); timer?.Stop(); return; }

            if (raw >= 1.0)
            {
                timer?.Stop();
                token.Dispose();
            }
        }

        if (delayMs > 0 || total > 0)
        {
            timer = new DispatcherTimer(TimeSpan.FromMilliseconds(FrameMs), DispatcherPriority.Render, (_, _) => Step());
            timer.Start();
        }

        token.OnCancel(() => timer?.Stop());
        return token;
    }

    public static Task RunAsync(TimeSpan duration, Action<double> apply, Func<double, double>? ease = null, int delayMs = 0)
    {
        var tcs = new TaskCompletionSource();
        Run(duration, t => apply(t), ease, delayMs).OnFinished(() => tcs.TrySetResult());
        return tcs.Task;
    }

    /// <summary>依次给一组控件做错峰入场。</summary>
    public static void Stagger<T>(IEnumerable<T> items, TimeSpan duration, int stepMs, Action<T, double> apply,
        Func<double, double>? ease = null, int startDelayMs = 0) where T : class
    {
        var i = 0;
        foreach (var item in items)
        {
            var target = item;
            Run(duration, t => apply(target, t), ease, startDelayMs + i * stepMs);
            i++;
        }
    }

    public static double Lerp(double from, double to, double t) => from + (to - from) * t;

    public static class Ease
    {
        public static double Linear(double t) => t;

        public static double CubicOut(double t)
        {
            var u = 1.0 - t;
            return 1.0 - u * u * u;
        }

        public static double ExpoOut(double t) => t >= 1 ? 1 : 1 - Math.Pow(2, -10 * t);

        public static double SineInOut(double t) => -(Math.Cos(Math.PI * t) - 1) / 2;

        public static double CubicInOut(double t)
            => t < 0.5 ? 4 * t * t * t : 1 - Math.Pow(-2 * t + 2, 3) / 2;

        public static Func<double, double> BackOut(double amplitude = 0.4)
            => t =>
            {
                var u = t - 1.0;
                return 1.0 + (amplitude + 1.0) * u * u * u + amplitude * u * u;
            };

        /// <summary>阻尼弹簧：轻微过冲后回稳，用于灵动岛弹入。</summary>
        public static double Spring(double t, double damping = 6.2, double frequency = 11.5)
        {
            if (t >= 1) return 1;
            var e = Math.Exp(-damping * t);
            return 1 - e * Math.Cos(frequency * t);
        }

        /// <summary>回弹感更强的弹簧，适合小控件入场。</summary>
        public static double SpringSoft(double t) => Spring(t, 5.0, 9.0);

        /// <summary>先快后慢并轻微回落，用于卡片抬起。</summary>
        public static double EaseOutQuint(double t) => 1 - Math.Pow(1 - t, 5);
    }

    /// <summary>可取消的动画句柄。</summary>
    public sealed class Cancellable : IDisposable
    {
        private Action? _onCancel;
        private Action? _onFinished;
        private bool _done;

        public bool IsCancelled { get; private set; }

        internal void OnCancel(Action action) => _onCancel = action;

        public void OnFinished(Action action) => _onFinished = action;

        internal void Finish()
        {
            if (_done) return;
            _done = true;
            _onFinished?.Invoke();
        }

        public void Cancel()
        {
            if (_done || IsCancelled) return;
            IsCancelled = true;
            _onCancel?.Invoke();
            Dispose();
        }

        public void Dispose()
        {
            if (_done) return;
            _done = true;
            _onFinished?.Invoke();
        }
    }
}
