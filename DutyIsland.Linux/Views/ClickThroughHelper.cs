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
    /// 用 X11 窗口 ID 设置输入形状。windowId 为 Avalonia 平台窗口句柄（XID）。
    /// 传入的矩形为相对窗口的坐标，只有矩形内区域可接收鼠标事件。
    /// </summary>
    public static bool SetInputShape(nint xid, int x, int y, int width, int height)
    {
        if (xid == IntPtr.Zero) return false;
        var display = IntPtr.Zero;
        try
        {
            display = XOpenDisplay(null);
            if (display == IntPtr.Zero) return false;

            var rect = new XRectangle
            {
                X = (short)x,
                Y = (short)y,
                Width = (ushort)Math.Max(0, width),
                Height = (ushort)Math.Max(0, height)
            };
            var result = XShapeCombineRectangles(display, (int)xid, ShapeSet, 0, 0,
                ref rect, 1, 0, 0);
            XSync(display, 0);
            return result != 0;
        }
        catch (DllNotFoundException) { return false; }
        catch (EntryPointNotFoundException) { return false; }
        finally
        {
            if (display != IntPtr.Zero) XCloseDisplay(display);
        }
    }
}
