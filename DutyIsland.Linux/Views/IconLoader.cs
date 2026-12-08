using Avalonia.Controls;
using Avalonia.Media.Imaging;
using System.Reflection;

namespace DutyIsland.Views;

/// <summary>从嵌入资源加载托盘图标</summary>
internal static class IconLoader
{
    public static WindowIcon LoadTrayIcon()
    {
        try
        {
            using var stream = Assembly.GetExecutingAssembly()
                .GetManifestResourceStream("DutyIsland.Assets.AppIcon.png");
            if (stream != null)
                return new WindowIcon(new Bitmap(stream));
        }
        catch { }

        // 兜底：生成一个 32x32 的纯色图标
        try
        {
            using var ms = new MemoryStream();
            using (var bmp = new Avalonia.Media.Imaging.WriteableBitmap(
                       new Avalonia.PixelSize(32, 32),
                       new Avalonia.Vector(96, 96),
                       Avalonia.Platform.PixelFormat.Bgra8888,
                       Avalonia.Platform.AlphaFormat.Premul))
            {
                using var fb = bmp.Lock();
                unsafe
                {
                    var ptr = (uint*)fb.Address;
                    for (var y = 0; y < 32; y++)
                    for (var x = 0; x < 32; x++)
                        ptr[y * fb.RowBytes / 4 + x] = 0xFFEF8D5B; // BGRA
                }
                bmp.Save(ms);
            }
            ms.Position = 0;
            return new WindowIcon(new Bitmap(ms));
        }
        catch
        {
            return null!;
        }
    }
}
