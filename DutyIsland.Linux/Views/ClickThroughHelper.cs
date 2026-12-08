using System.Runtime.InteropServices;

namespace DutyIsland.Views;

/// <summary>
/// Linux/X11 鼠标穿透：用 XShape 把窗口输入区域限定到中间的灵动岛矩形，
/// 其余透明区域让鼠标事件穿透到下层窗口。Wayland 下调用会失败，静默忽略。
/// </summary>
internal static class ClickThroughHelper
{
    private const string LibX11 = "libX11.so.6";
    private const string LibXext = "libXext.so.6";

    [DllImport(LibX11)] private static extern IntPtr XOpenDisplay(string? name);
    [DllImport(LibX11)] private static extern int XCloseDisplay(IntPtr display);
    [DllImport(LibX11)] private static extern IntPtr XDefaultRootWindow(IntPtr display);
    [DllImport(LibX11)] private static extern int XCreateSimpleWindow(IntPtr display, IntPtr parent, int x, int y, uint w, uint h, uint bw, ulong border, ulong background);
    [DllImport(LibX11)] private static extern int XDestroyWindow(IntPtr display, int window);
    [DllImport(LibX11)] private static extern int XSync(IntPtr display, int discard);

    [DllImport(LibXext)] private static extern int XShapeCombineRectangles(IntPtr display, int window, int shape_op, int x_off, int y_off, ref XRectangle rectangles, int nrects, int rects_set, int ordering);
    [DllImport(LibXext, EntryPoint = "XShapeCombineRectangles")] private static extern int XShapeCombineRectanglesArray(IntPtr display, int window, int shape_op, int x_off, int y_off, [In] XRectangle[] rectangles, int nrects, int rects_set, int ordering);
    [DllImport(LibXext)] private static extern int XShapeCombineMask(IntPtr display, int window, int shape_op, int x_off, int y_off, IntPtr pixmap, int op);

    private const int ShapeSet = 0;
    private const int ShapeBounding = 0;
    private const int ShapeInput = 2;

    [StructLayout(LayoutKind.Sequential)]
    private struct XRectangle
    {
        public short X;
        public short Y;
        public ushort Width;
        public ushort Height;
    }

    /// <summary>
    /// 用 X11 窗口 ID 设置窗口的可见形状与输入形状，均为圆角矩形扫描线。
    /// 这样窗口的方形背景会被裁掉，圆角外的鼠标事件也会穿透。
    /// 坐标和尺寸为物理像素（X11 设备像素）。
    /// </summary>
    public static bool SetRoundedShape(nint xid, int x, int y, int width, int height, int radius)
    {
        if (xid == IntPtr.Zero || width <= 0 || height <= 0) return false;

        var rects = BuildRoundedRects(x, y, width, height, radius);
        if (rects.Length == 0) return false;

        var display = IntPtr.Zero;
        try
        {
            display = XOpenDisplay(null);
            if (display == IntPtr.Zero) return false;

            var wid = (int)xid;
            var ok1 = XShapeCombineRectanglesArray(display, wid, ShapeBounding, 0, 0, rects, rects.Length, 0, 0);
            var ok2 = XShapeCombineRectanglesArray(display, wid, ShapeInput, 0, 0, rects, rects.Length, 0, 0);
            XSync(display, 0);
            return ok1 != 0 && ok2 != 0;
        }
        catch (DllNotFoundException) { return false; }
        catch (EntryPointNotFoundException) { return false; }
        finally
        {
            if (display != IntPtr.Zero) XCloseDisplay(display);
        }
    }

    private static XRectangle[] BuildRoundedRects(int x, int y, int width, int height, int radius)
    {
        radius = Math.Clamp(radius, 0, Math.Min(width, height) / 2);
        var list = new List<XRectangle>(height);
        for (var row = 0; row < height; row++)
        {
            var dy = row < radius ? radius - 1 - row : (row >= height - radius ? row - (height - radius) : -1);
            var inset = 0;
            if (dy >= 0 && radius > 0)
                inset = (int)Math.Ceiling(radius - Math.Sqrt(Math.Max(0, radius * radius - dy * dy)));
            var rw = Math.Max(0, width - inset * 2);
            if (rw == 0) continue;
            list.Add(new XRectangle
            {
                X = (short)(x + inset),
                Y = (short)(y + row),
                Width = (ushort)rw,
                Height = 1
            });
        }
        return list.ToArray();
    }
}
