using Avalonia.Controls;
using Avalonia.Media.Imaging;
using Avalonia.Platform;

namespace DutyIsland.Views;

/// <summary>从 Avalonia 资源系统加载应用图标（托盘与窗口共用）</summary>
internal static class IconLoader
{
    private static WindowIcon? _cached;

    public static WindowIcon LoadTrayIcon()
    {
        if (_cached != null) return _cached;

        // AvaloniaResource 用 avares:// 访问，不能用 GetManifestResourceStream
        foreach (var path in new[]
                 {
                     "avares://DutyIsland/Assets/AppIcon.png",
                     "avares://DutyIsland/Assets/AppIcon.ico"
                 })
        {
            try
            {
                using var stream = AssetLoader.Open(new Uri(path));
                if (stream == null) continue;
                _cached = new WindowIcon(new Bitmap(stream));
                return _cached;
            }
            catch
            {
                // 尝试下一个路径
            }
        }

        // 兜底：蓝色圆角方块（不再使用橙色纯色块）
        try
        {
            using var ms = new MemoryStream();
            using (var bmp = new Avalonia.Media.Imaging.WriteableBitmap(
                       new Avalonia.PixelSize(64, 64),
                       new Avalonia.Vector(96, 96),
                       PixelFormat.Bgra8888,
                       AlphaFormat.Premul))
            {
                using var fb = bmp.Lock();
                unsafe
                {
                    var ptr = (uint*)fb.Address;
                    for (var y = 0; y < 64; y++)
                    for (var x = 0; x < 64; x++)
                    {
                        var inside = x >= 8 && x < 56 && y >= 8 && y < 56;
                        ptr[y * fb.RowBytes / 4 + x] = inside ? 0xFFEF8B5B : 0x00000000; // BGRA: #5B8DEF
                    }
                }
                bmp.Save(ms);
            }
            ms.Position = 0;
            _cached = new WindowIcon(new Bitmap(ms));
            return _cached;
        }
        catch
        {
            return null!;
        }
    }
}
