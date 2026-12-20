using System.IO;
using System.Text.Json;
using DutyIsland.Models;

namespace DutyIsland.Services;

public class ConfigService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    private readonly string _configDir;
    private readonly string _configPath;

    public DutyConfig Config { get; private set; } = new();

    /// <summary>配置发生变化时触发</summary>
    public event Action? ConfigChanged;

    public ConfigService()
    {
        _configDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "DutyIsland");
        _configPath = Path.Combine(_configDir, "config.json");
    }

    public void Load()
    {
        try
        {
            if (File.Exists(_configPath))
            {
                var json = File.ReadAllText(_configPath);
                Config = JsonSerializer.Deserialize<DutyConfig>(json, JsonOptions) ?? DutyConfig.CreateDefault();
            }
            else
            {
                Config = DutyConfig.CreateDefault();
                Save();
            }
        }
        catch
        {
            Config = DutyConfig.CreateDefault();
        }
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(_configDir);
            var json = JsonSerializer.Serialize(Config, JsonOptions);
            File.WriteAllText(_configPath, json);
            ConfigChanged?.Invoke();
        }
        catch
        {
            // 配置保存失败时静默处理，避免影响主界面
        }
    }

    public string ConfigPath => _configPath;

    /// <summary>
    /// 静默应用云端下发的配置：写盘但不触发 ConfigChanged，
    /// 供云同步拉取时调用，避免"拉取→触发变更→又上传"的循环。
    /// </summary>
    public void ApplyRemote(DutyConfig remote)
    {
        try
        {
            Directory.CreateDirectory(_configDir);
            var json = JsonSerializer.Serialize(remote, JsonOptions);
            File.WriteAllText(_configPath, json);
            Config = remote;
        }
        catch
        {
            // 静默处理，与 Save 保持一致
        }
    }

    /// <summary>仅通知界面刷新（配置已由 ApplyRemote 静默写入），不写盘</summary>
    public void NotifyConfigChanged() => ConfigChanged?.Invoke();
}
