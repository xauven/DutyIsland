using System.Diagnostics;
using System.Text;

namespace DutyIsland.Services;

/// <summary>
/// 开机自启：写入 XDG autostart 目录的 .desktop 文件。
/// 兼容主流 Linux 桌面环境（GNOME / KDE / XFCE / LXQt 等）。
/// </summary>
public static class StartupService
{
    private const string DesktopFileName = "dutyisland.desktop";

    private static string DesktopFileDir =>
        Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "autostart");

    private static string DesktopFilePath => Path.Combine(DesktopFileDir, DesktopFileName);

    /// <summary>当前是否已设置开机自启</summary>
    public static bool IsEnabled()
    {
        try
        {
            return File.Exists(DesktopFilePath) && !IsHidden(DesktopFilePath);
        }
        catch
        {
            return false;
        }
    }

    /// <summary>开启或关闭开机自启；路径始终指向当前正在运行的程序</summary>
    public static void SetEnabled(bool enabled)
    {
        try
        {
            if (!enabled)
            {
                if (File.Exists(DesktopFilePath)) File.Delete(DesktopFilePath);
                return;
            }

            var exe = GetExePath();
            if (string.IsNullOrWhiteSpace(exe)) return;

            Directory.CreateDirectory(DesktopFileDir);
            var sb = new StringBuilder();
            sb.AppendLine("[Desktop Entry]");
            sb.AppendLine("Type=Application");
            sb.AppendLine("Name=DutyIsland");
            sb.AppendLine("GenericName=班级值日灵动岛");
            sb.AppendLine("Comment=桌面班级值日提醒工具");
            sb.AppendLine("Exec=" + QuoteExec(exe));
            sb.AppendLine("Icon=dutyisland");
            sb.AppendLine("Terminal=false");
            sb.AppendLine("Categories=Education;Utility;");
            sb.AppendLine("X-GNOME-Autostart-enabled=true");
            sb.AppendLine("NoDisplay=false");
            File.WriteAllText(DesktopFilePath, sb.ToString(), Encoding.UTF8);
        }
        catch
        {
            // autostart 目录不可写时静默失败，不影响主程序
        }
    }

    private static bool IsHidden(string path)
    {
        try
        {
            foreach (var line in File.ReadLines(path))
                if (line.Trim().Equals("Hidden=true", StringComparison.OrdinalIgnoreCase))
                    return true;
            return false;
        }
        catch
        {
            return false;
        }
    }

    private static string QuoteExec(string exe)
    {
        // .desktop 的 Exec 需要转义反斜杠、引号与空格
        var escaped = exe.Replace("\\", "\\\\").Replace("\"", "\\\"");
        return '"' + escaped + '"';
    }

    private static string GetExePath()
    {
        try
        {
            var main = Process.GetCurrentProcess().MainModule;
            if (main != null && !string.IsNullOrWhiteSpace(main.FileName))
                return main.FileName!;
        }
        catch { }

        // 兜底：从命令行参数或程序集位置推断（含 AppHost 的可执行文件）
        var asm = System.Reflection.Assembly.GetEntryAssembly()?.Location;
        if (!string.IsNullOrWhiteSpace(asm))
        {
            var dir = Path.GetDirectoryName(asm)!;
            var candidate = Path.Combine(dir, "DutyIsland");
            if (File.Exists(candidate)) return candidate;
        }
        return string.Empty;
    }
}
