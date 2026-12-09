using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace DutyIsland.Models;

/// <summary>轮换方式</summary>
public enum RotationMode
{
    /// <summary>每天按名单顺序轮换一批</summary>
    Daily,
    /// <summary>每周换一批，一周内每天都是同一批人</summary>
    Weekly,
    /// <summary>按周次 + 星期几排班</summary>
    WeeklyByDay
}

public class Student : INotifyPropertyChanged
{
    private string _name = string.Empty;
    public string Name
    {
        get => _name;
        set { if (_name != value) { _name = value; OnPropertyChanged(); } }
    }
    public string Note { get; set; } = string.Empty;
    public bool Enabled { get; set; } = true;

    public event PropertyChangedEventHandler? PropertyChanged;
    private void OnPropertyChanged([CallerMemberName] string? name = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}

/// <summary>值日小组（分组值日功能）</summary>
public class DutyGroup : INotifyPropertyChanged
{
    private string _name = string.Empty;
    public string Name
    {
        get => _name;
        set { if (_name != value) { _name = value; OnPropertyChanged(); } }
    }
    /// <summary>组成员姓名列表</summary>
    public List<string> Members { get; set; } = new();
    public bool Enabled { get; set; } = true;

    public event PropertyChangedEventHandler? PropertyChanged;
    private void OnPropertyChanged([CallerMemberName] string? name = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}

public class DutyTaskItem : INotifyPropertyChanged
{
    private string _name = string.Empty;
    private string _icon = "🧹";
    public string Name
    {
        get => _name;
        set { if (_name != value) { _name = value; OnPropertyChanged(); } }
    }
    public string Icon
    {
        get => _icon;
        set { if (_icon != value) { _icon = value; OnPropertyChanged(); } }
    }
    public string Color { get; set; } = "#62CDFF";

    public event PropertyChangedEventHandler? PropertyChanged;
    private void OnPropertyChanged([CallerMemberName] string? name = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}

public class DutyConfig
{
    public string ClassName { get; set; } = "高一(1)班";
    public List<Student> Students { get; set; } = new();
    public List<DutyTaskItem> Tasks { get; set; } = new();

    /// <summary>轮换模式</summary>
    public RotationMode Mode { get; set; } = RotationMode.Daily;

    /// <summary>每天值日人数</summary>
    public int StudentsPerDay { get; set; } = 4;

    /// <summary>是否启用分组值日（按小组轮换）</summary>
    public bool UseGroups { get; set; } = false;
    /// <summary>值日小组列表</summary>
    public List<DutyGroup> Groups { get; set; } = new();

    /// <summary>轮换起算日期 yyyy-MM-dd</summary>
    public string StartDate { get; set; } = "2026-09-01";

    /// <summary>是否跳过周末</summary>
    public bool SkipWeekend { get; set; } = true;

    /// <summary>主题：Dark / Light</summary>
    public string Theme { get; set; } = "Dark";

    /// <summary>主题强调色</summary>
    public string AccentColor { get; set; } = "#5B8DEF";

    /// <summary>手动指定排班 key=yyyy-MM-dd value=姓名列表</summary>
    public Dictionary<string, List<string>> Overrides { get; set; } = new();

    // ===== 新增：倒计日 =====
    public bool ShowCountdown { get; set; } = true;
    public string CountdownTitle { get; set; } = "期末考试";
    public string CountdownDate { get; set; } = "2027-01-15";

    // ===== 新增：实时天气（ClassIsland 同款 · 小米天气）=====
    public bool ShowWeather { get; set; } = true;
    public bool WeatherAutoLocate { get; set; } = true;   // 自动 IP 定位
    public string WeatherCity { get; set; } = "";          // 手动指定城市（自动定位关闭时生效）
    public string WeatherText { get; set; } = "获取中...";

    // ===== 新增：值日提醒 =====
    public bool ReminderEnabled { get; set; } = true;
    public string ReminderTime { get; set; } = "07:30";
    public int ReminderDuration { get; set; } = 10;

    // ===== 新增：动画开关 =====
    public bool AnimationsEnabled { get; set; } = true;

    /// <summary>灵动岛整体缩放比例（兼容旧配置，宽度未单独设置时回退到它）</summary>
    public double IslandScale { get; set; } = 1.0;

    /// <summary>灵动岛横向缩放（0.6 ~ 2.0），1 = 原始宽度</summary>
    public double IslandWidthScale { get; set; } = 0;

    /// <summary>灵动岛纵向缩放（0.7 ~ 2.0），1 = 原始高度</summary>
    public double IslandHeightScale { get; set; } = 0;

    /// <summary>实际生效的横向缩放</summary>
    public double EffectiveWidthScale => IslandWidthScale > 0 ? IslandWidthScale : (IslandScale > 0 ? IslandScale : 1);

    /// <summary>实际生效的纵向缩放</summary>
    public double EffectiveHeightScale => IslandHeightScale > 0 ? IslandHeightScale : (IslandScale > 0 ? IslandScale : 1);

    // ===== 首次启动向导是否已完成 =====
    public bool SetupCompleted { get; set; } = false;

    // ===== 在线更新：用户选择「稍后再说」时跳过的版本号 =====
    public string SkippedUpdateVersion { get; set; } = string.Empty;

    public static DutyConfig CreateDefault() => new()
    {
        Students = new List<Student>
        {
            new() { Name = "张明轩" }, new() { Name = "李思雨" },
            new() { Name = "王浩然" }, new() { Name = "陈一诺" },
            new() { Name = "刘子涵" }, new() { Name = "赵梓萱" },
            new() { Name = "孙嘉豪" }, new() { Name = "周雨桐" },
            new() { Name = "吴俊杰" }, new() { Name = "郑欣怡" },
            new() { Name = "黄艺博" }, new() { Name = "何佳琪" },
            new() { Name = "高宇轩" }, new() { Name = "林可欣" },
            new() { Name = "马天佑" }, new() { Name = "罗诗涵" }
        },
        Tasks = new List<DutyTaskItem>
        {
            new() { Name = "扫地", Icon = "🧹", Color = "#62CDFF" },
            new() { Name = "拖地", Icon = "🧽", Color = "#A78BFA" },
            new() { Name = "擦黑板", Icon = "📋", Color = "#FFB86C" },
            new() { Name = "倒垃圾", Icon = "🗑️", Color = "#7EE2B8" }
        }
    };
}

/// <summary>某一天计算出的值日结果</summary>
public class DailyDuty
{
    public DateTime Date { get; set; }
    public List<Student> Students { get; set; } = new();
    public bool IsManual { get; set; }
    public bool IsRestDay { get; set; }
    /// <summary>值日小组名称（分组模式）</summary>
    public string GroupName { get; set; } = string.Empty;
}
