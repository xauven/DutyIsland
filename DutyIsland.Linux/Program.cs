using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using DutyIsland.Services;
using System.Threading;

namespace DutyIsland;

internal static class Program
{
    private static FileStream? _instanceLock;

    [STAThread]
    public static void Main(string[] args)
    {
        // 统一中文区域设置：日期控件、星期与数字格式在纯 InvariantCulture 的 Linux 上会显示成英文
        try
        {
            var cn = new System.Globalization.CultureInfo("zh-CN");
            System.Globalization.CultureInfo.DefaultThreadCurrentCulture = cn;
            System.Globalization.CultureInfo.DefaultThreadCurrentUICulture = cn;
        }
        catch
        {
            // 系统缺少 zh-CN 数据时保持默认区域，不影响启动
        }

        // 单实例：用文件锁（Linux 无 Windows Mutex 的跨用户语义，文件锁更可靠）
        var lockPath = Path.Combine(Paths.ConfigDir, "instance.lock");
        try
        {
            Directory.CreateDirectory(Paths.ConfigDir);
            _instanceLock = new FileStream(lockPath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        }
        catch (IOException)
        {
            // 只有锁确实被另一个实例占用才退出；
            // 目录不可写之类的 IO 问题不应阻止启动（麒麟/银河的受限会话里很常见）
            if (LockHeld(lockPath))
            {
                Console.WriteLine("DutyIsland 已在运行。");
                return;
            }
            Console.Error.WriteLine($"提示：实例锁不可用（{lockPath}），已跳过单实例检查。");
        }

        try
        {
            BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
        }
        finally
        {
            _instanceLock?.Dispose();
            _instanceLock = null;
        }
    }

    public static AppBuilder BuildAvaloniaApp()
        => AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .LogToTrace();

    /// <summary>探测锁文件是否被其它实例独占持有。</summary>
    private static bool LockHeld(string path)
    {
        try
        {
            using var probe = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            return false;
        }
        catch (FileNotFoundException)
        {
            return false;
        }
        catch (IOException)
        {
            return true;
        }
        catch
        {
            return false;
        }
    }
}
