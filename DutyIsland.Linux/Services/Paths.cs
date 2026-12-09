namespace DutyIsland.Services;

/// <summary>
/// 统一的用户配置目录解析。
/// Linux 上 <see cref="Environment.SpecialFolder.ApplicationData"/> 依赖 HOME / XDG_CONFIG_HOME，
/// 在 root、systemd 服务、精简容器或麒麟的某些登录会话里可能返回空串；
/// 此时退回 $HOME/.config，再不行退回临时目录，避免把配置写进工作目录。
/// </summary>
internal static class Paths
{
    public static string ConfigRoot { get; } = ResolveConfigRoot();

    public static string ConfigDir => Path.Combine(ConfigRoot, "DutyIsland");

    public static string ConfigFile => Path.Combine(ConfigDir, "config.json");

    private static string ResolveConfigRoot()
    {
        var data = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        if (!string.IsNullOrWhiteSpace(data)) return data;

        var xdg = Environment.GetEnvironmentVariable("XDG_CONFIG_HOME");
        if (!string.IsNullOrWhiteSpace(xdg)) return xdg;

        var home = Environment.GetEnvironmentVariable("HOME");
        if (!string.IsNullOrWhiteSpace(home)) return Path.Combine(home, ".config");

        // 最后手段：仍然给一个可写目录，保证程序能启动
        return Path.Combine(Path.GetTempPath(), "dutyisland-config");
    }
}
