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
        _configDir = Paths.ConfigDir;
        _configPath = Paths.ConfigFile;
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

    /// <summary>仅广播配置变更（拖动滑块时用，避免每帧写文件）。</summary>
    public void NotifyLive() => ConfigChanged?.Invoke();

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

    /// <summary>应用云端配置：静默写盘，不触发 ConfigChanged（避免同步循环）。</summary>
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
            // 静默处理
        }
    }

    /// <summary>手动广播配置变更（云同步拉取后通知界面刷新）。</summary>
    public void NotifyConfigChanged() => ConfigChanged?.Invoke();

    public string ConfigPath => _configPath;
}
