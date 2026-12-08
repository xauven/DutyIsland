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
        // 单实例：用文件锁（Linux 无 Windows Mutex 的跨用户语义，文件锁更可靠）
        var lockPath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "DutyIsland", "instance.lock");
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(lockPath)!);
            _instanceLock = new FileStream(lockPath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        }
        catch (IOException)
        {
            // 已有实例在运行：直接退出（Linux 下无法像 Windows 那样唤起窗口，托盘仍由原实例提供）
            Console.WriteLine("DutyIsland 已在运行。");
            return;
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
}
