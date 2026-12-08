using Avalonia.Threading;

namespace DutyIsland.Views;

/// <summary>
/// 跨平台补间动画：按帧回调 0~1 进度，调用方自行插值。
/// 用 DispatcherTimer 之外的 async 循环实现，避免依赖 Avalonia 各版本 Animation API 差异。
/// </summary>
internal static class UiAnim
{
    public static void Run(TimeSpan duration, Action<double> apply, Func<double, double>? ease = null, int delayMs = 0)
        => _ = RunAsync(duration, apply, ease, delayMs);

    public static async Task RunAsync(TimeSpan duration, Action<double> apply,
        Func<double, double>? ease = null, int delayMs = 0)
    {
        if (delayMs > 0) await Task.Delay(delayMs).ConfigureAwait(true);

        var total = Math.Max(1.0, duration.TotalMilliseconds);
        var sw = System.Diagnostics.Stopwatch.StartNew();
        while (sw.Elapsed.TotalMilliseconds < total)
        {
            var raw = Math.Min(1.0, sw.Elapsed.TotalMilliseconds / total);
            var value = ease == null ? raw : ease(raw);
            await Dispatcher.UIThread.InvokeAsync(() => apply(value));
            await Task.Delay(16);
        }
        await Dispatcher.UIThread.InvokeAsync(() => apply(1.0));
    }

    public static double Lerp(double from, double to, double t) => from + (to - from) * t;

    public static class Ease
    {
        public static double CubicOut(double t)
        {
            var u = 1.0 - t;
            return 1.0 - u * u * u;
        }

        public static double CubicInOut(double t)
            => t < 0.5 ? 4 * t * t * t : 1 - Math.Pow(-2 * t + 2, 3) / 2;

        public static Func<double, double> BackOut(double amplitude = 0.4)
            => t =>
            {
                var u = t - 1.0;
                return 1.0 + (amplitude + 1.0) * u * u * u + amplitude * u * u;
            };
    }
}
