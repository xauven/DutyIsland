using System.Diagnostics;
using Microsoft.Win32;

namespace DutyIsland.Services;

/// <summary>
/// 开机自启：读写当前用户的 Run 键。
/// 便携版与安装包版通用；与安装包里的「开机自动启动」任务使用同一个值名。
/// </summary>
public static class StartupService
{
    private const string RunSubKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "DutyIsland";

    /// <summary>当前是否已设置开机自启</summary>
    public static bool IsEnabled()
    {
        try
        {
            using (var key = Registry.CurrentUser.OpenSubKey(RunSubKey, false))
            {
                var value = key == null ? null : key.GetValue(ValueName) as string;
                return !string.IsNullOrWhiteSpace(value);
            }
        }
        catch
        {
            return false;
        }
    }

    /// <summary>开启或关闭开机自启；路径始终指向当前正在运行的 exe</summary>
    public static void SetEnabled(bool enabled)
    {
        try
        {
            using (var key = Registry.CurrentUser.OpenSubKey(RunSubKey, true))
            {
                if (key == null) return;
                if (enabled)
                {
                    var exe = GetExePath();
                    if (string.IsNullOrWhiteSpace(exe)) return;
                    key.SetValue(ValueName, "\"" + exe + "\"", RegistryValueKind.String);
                }
                else
                {
                    key.DeleteValue(ValueName, false);
                }
            }
        }
        catch
        {
            // 注册表不可写时静默失败，不影响主程序
        }
    }

    private static string GetExePath()
    {
        try
        {
            var main = Process.GetCurrentProcess().MainModule;
            return main == null ? string.Empty : main.FileName ?? string.Empty;
        }
        catch
        {
            return string.Empty;
        }
    }
}
