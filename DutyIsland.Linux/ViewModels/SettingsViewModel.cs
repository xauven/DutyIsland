using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows.Input;
using DutyIsland.Models;
using DutyIsland.Services;

namespace DutyIsland.ViewModels;

public class SettingsViewModel : INotifyPropertyChanged
{
    private readonly ConfigService _config;
    private readonly WeatherService? _weather;
    private string _newStudentName = string.Empty;
    private bool _suppressAutoSave;

    private string _className = string.Empty;
    private int _studentsPerDay;
    private DateTime? _startDate;
    private bool _skipWeekend;
    private string _theme = "Dark";
    private string _accentColor = "#5B8DEF";
    private RotationMode _mode;
    private bool _useGroups;
    private string _newGroupName = string.Empty;
    private string _newGroupMembers = string.Empty;

    // 新增配置字段
    private bool _showCountdown;
    private string _countdownTitle = string.Empty;
    private DateTime? _countdownDate;
    private bool _showWeather;
    private bool _weatherAutoLocate = true;
    private string _weatherCity = "";
    private string _weatherText = string.Empty;
    private string _weatherStatus = string.Empty;
    private bool _reminderEnabled;
    private string _reminderTime = string.Empty;
    private int _reminderDuration;
    private bool _animationsEnabled;
    private bool _autoStartEnabled;
    private double _islandScale = 1.0;
    private double _islandWidthScale = 1.0;
    private double _islandHeightScale = 1.0;

    public SettingsViewModel(ConfigService config, WeatherService? weather = null)
    {
        _suppressAutoSave = true;
        _config = config;
        _weather = weather;
        var cfg = config.Config;

        ClassName = cfg.ClassName;
        Mode = cfg.Mode;
        _useGroups = cfg.UseGroups;
        StudentsPerDay = cfg.StudentsPerDay;
        StartDate = DateTime.TryParse(cfg.StartDate, out var sd) ? sd : DateTime.Today;
        SkipWeekend = cfg.SkipWeekend;
        Theme = cfg.Theme;
        AccentColor = cfg.AccentColor;
        ShowCountdown = cfg.ShowCountdown;
        CountdownTitle = cfg.CountdownTitle;
        CountdownDate = DateTime.TryParse(cfg.CountdownDate, out var cd) ? cd : DateTime.Today.AddMonths(1);
        ShowWeather = cfg.ShowWeather;
        WeatherAutoLocate = cfg.WeatherAutoLocate;
        WeatherCity = cfg.WeatherCity;
        WeatherText = cfg.WeatherText;
        if (_weather != null)
        {
            _weather.WeatherChanged += () =>
            {
                WeatherStatus = _weather.StatusText;
                WeatherText = _weather.Current != null
                    ? $"{_weather.Current.DisplayText} · {_weather.Current.CityName}"
                    : "获取失败";
            };
            WeatherStatus = _weather.StatusText;
            WeatherText = _weather.Current != null
                ? $"{_weather.Current.DisplayText} · {_weather.Current.CityName}"
                : cfg.WeatherText;
        }
        ReminderEnabled = cfg.ReminderEnabled;
        ReminderTime = cfg.ReminderTime;
        ReminderDuration = cfg.ReminderDuration;
        AnimationsEnabled = cfg.AnimationsEnabled;
        _islandScale = cfg.IslandScale <= 0 ? 1.0 : cfg.IslandScale;
        _islandWidthScale = Math.Clamp(cfg.EffectiveWidthScale, 0.6, 2.0);
        _islandHeightScale = Math.Clamp(cfg.EffectiveHeightScale, 0.7, 2.0);
        // 开机自启状态以 XDG autostart 文件为准
        AutoStartEnabled = StartupService.IsEnabled();

        foreach (var s in cfg.Students)
            Students.Add(s);
        foreach (var t in cfg.Tasks)
            Tasks.Add(t);
        foreach (var g in cfg.Groups)
            Groups.Add(g);

        // 订阅列表项的属性变化，编辑任务名/学生名时也能自动保存
        Students.CollectionChanged += (_, e) =>
        {
            if (e.NewItems != null)
                foreach (INotifyPropertyChanged item in e.NewItems) item.PropertyChanged += OnItemChanged;
            if (e.OldItems != null)
                foreach (INotifyPropertyChanged item in e.OldItems) item.PropertyChanged -= OnItemChanged;
            AutoSave();
        };
        Tasks.CollectionChanged += (_, e) =>
        {
            if (e.NewItems != null)
                foreach (INotifyPropertyChanged item in e.NewItems) item.PropertyChanged += OnItemChanged;
            if (e.OldItems != null)
                foreach (INotifyPropertyChanged item in e.OldItems) item.PropertyChanged -= OnItemChanged;
            AutoSave();
        };
        Groups.CollectionChanged += (_, e) =>
        {
            if (e.NewItems != null)
                foreach (INotifyPropertyChanged item in e.NewItems) item.PropertyChanged += OnItemChanged;
            if (e.OldItems != null)
                foreach (INotifyPropertyChanged item in e.OldItems) item.PropertyChanged -= OnItemChanged;
            AutoSave();
        };
        foreach (var g in Groups) g.PropertyChanged += OnItemChanged;
        foreach (var s in Students) s.PropertyChanged += OnItemChanged;
        foreach (var t in Tasks) t.PropertyChanged += OnItemChanged;

        AddStudentCommand = new RelayCommand(AddStudent);
        RemoveStudentCommand = new RelayCommand<Student>(RemoveStudent);
        AddGroupCommand = new RelayCommand(AddGroup);
        RemoveGroupCommand = new RelayCommand<DutyGroup>(RemoveGroup);
        AddTaskCommand = new RelayCommand(AddTask);
        RemoveTaskCommand = new RelayCommand<DutyTaskItem>(RemoveTask);
        SaveCommand = new RelayCommand(Save);
        RefreshWeatherCommand = new RelayCommand(RefreshWeatherNow);
        ResetIslandSizeCommand = new RelayCommand(ResetIslandSize);

        _suppressAutoSave = false;
    }

    private void OnItemChanged(object? sender, PropertyChangedEventArgs e) => AutoSave();

    // ===== 属性：setter 里自动保存 =====
    public string ClassName
    {
        get => _className;
        set { if (Set(ref _className, value)) AutoSave(); }
    }

    public RotationMode Mode
    {
        get => _mode;
        set { if (Set(ref _mode, value)) AutoSave(); }
    }

    public int StudentsPerDay
    {
        get => _studentsPerDay;
        set { if (Set(ref _studentsPerDay, value)) AutoSave(); }
    }

    public DateTime? StartDate
    {
        get => _startDate;
        set { if (Set(ref _startDate, value)) AutoSave(); }
    }

    public bool SkipWeekend
    {
        get => _skipWeekend;
        set { if (Set(ref _skipWeekend, value)) AutoSave(); }
    }

    public string Theme
    {
        get => _theme;
        set { if (Set(ref _theme, value)) AutoSave(); }
    }

    public string AccentColor
    {
        get => _accentColor;
        set { if (Set(ref _accentColor, value)) AutoSave(); }
    }

    public bool ShowCountdown
    {
        get => _showCountdown;
        set { if (Set(ref _showCountdown, value)) AutoSave(); }
    }
    public string CountdownTitle
    {
        get => _countdownTitle;
        set { if (Set(ref _countdownTitle, value)) AutoSave(); }
    }
    public DateTime? CountdownDate
    {
        get => _countdownDate;
        set { if (Set(ref _countdownDate, value)) AutoSave(); }
    }
    public bool ShowWeather
    {
        get => _showWeather;
        set { if (Set(ref _showWeather, value)) AutoSave(); }
    }
    public string WeatherText
    {
        get => _weatherText;
        set { if (Set(ref _weatherText, value)) AutoSave(); }
    }
    public bool WeatherAutoLocate
    {
        get => _weatherAutoLocate;
        set { if (Set(ref _weatherAutoLocate, value)) AutoSave(); }
    }
    public string WeatherCity
    {
        get => _weatherCity;
        set { if (Set(ref _weatherCity, value)) AutoSave(); }
    }
    public string WeatherStatus
    {
        get => _weatherStatus;
        set => Set(ref _weatherStatus, value);
    }
    public bool ReminderEnabled
    {
        get => _reminderEnabled;
        set { if (Set(ref _reminderEnabled, value)) AutoSave(); }
    }
    public string ReminderTime
    {
        get => _reminderTime;
        set { if (Set(ref _reminderTime, value)) AutoSave(); }
    }
    public int ReminderDuration
    {
        get => _reminderDuration;
        set { if (Set(ref _reminderDuration, value)) AutoSave(); }
    }
    public bool AnimationsEnabled
    {
        get => _animationsEnabled;
        set { if (Set(ref _animationsEnabled, value)) AutoSave(); }
    }

    /// <summary>灵动岛宽度（60% ~ 200%）</summary>
    public double IslandWidthPercent
    {
        get => Math.Round(_islandWidthScale * 100);
        set
        {
            var v = Math.Clamp(value, 60, 200);
            if (!Set(ref _islandWidthScale, v / 100.0)) return;
            OnPropertyChanged(nameof(IslandWidthText));
            LiveApply();
        }
    }

    /// <summary>灵动岛高度（70% ~ 200%）</summary>
    public double IslandHeightPercent
    {
        get => Math.Round(_islandHeightScale * 100);
        set
        {
            var v = Math.Clamp(value, 70, 200);
            if (!Set(ref _islandHeightScale, v / 100.0)) return;
            OnPropertyChanged(nameof(IslandHeightText));
            LiveApply();
        }
    }

    public string IslandWidthText => $"{IslandWidthPercent:0}%";

    public string IslandHeightText => $"{IslandHeightPercent:0}%";

    /// <summary>恢复默认：宽 100% / 高 100%</summary>
    public ICommand ResetIslandSizeCommand { get; private set; } = null!;

    private void ResetIslandSize()
    {
        IslandWidthPercent = 100;
        IslandHeightPercent = 100;
    }

    /// <summary>拖动时先只广播、不写盘，避免每帧 IO</summary>
    private void LiveApply()
    {
        var cfg = _config.Config;
        cfg.IslandWidthScale = _islandWidthScale;
        cfg.IslandHeightScale = _islandHeightScale;
        _config.NotifyLive();
    }

    /// <summary>重新拉一次天气（自动定位或手动城市都走这里）</summary>
    public ICommand RefreshWeatherCommand { get; private set; } = null!;

    private async void RefreshWeatherNow()
    {
        if (_weather == null)
        {
            WeatherStatus = "天气服务不可用";
            return;
        }
        WeatherStatus = WeatherAutoLocate ? "正在按 IP 定位…" : $"正在查询「{WeatherCity}」…";
        var city = WeatherAutoLocate ? null : WeatherCity;
        try
        {
            await _weather.RefreshAsync(city, WeatherAutoLocate);
            WeatherStatus = _weather.StatusText;
        }
        catch (Exception ex)
        {
            WeatherStatus = $"获取失败：{ex.Message}";
        }
    }

    /// <summary>开机自启：直接同步到 autostart 文件，不写入 config，便携版也可用</summary>
    public bool AutoStartEnabled
    {
        get => _autoStartEnabled;
        set
        {
            if (Set(ref _autoStartEnabled, value) && !_suppressAutoSave)
                StartupService.SetEnabled(value);
        }
    }

    public bool UseGroups
    {
        get => _useGroups;
        set { if (Set(ref _useGroups, value)) AutoSave(); }
    }
    public string NewGroupName
    {
        get => _newGroupName;
        set => Set(ref _newGroupName, value);
    }
    public string NewGroupMembers
    {
        get => _newGroupMembers;
        set => Set(ref _newGroupMembers, value);
    }
    public ObservableCollection<DutyGroup> Groups { get; } = new();

    public string NewStudentName
    {
        get => _newStudentName;
        set => Set(ref _newStudentName, value);
    }

    public ObservableCollection<Student> Students { get; } = new();
    public ObservableCollection<DutyTaskItem> Tasks { get; } = new();

    public ICommand AddGroupCommand { get; }
    public ICommand RemoveGroupCommand { get; }
    public ICommand AddStudentCommand { get; }
    public ICommand RemoveStudentCommand { get; }
    public ICommand AddTaskCommand { get; }
    public ICommand RemoveTaskCommand { get; }
    public ICommand SaveCommand { get; }

    public string[] Modes => new[] { "每日轮换", "每周轮换", "按周次+星期" };
    public string[] Themes => new[] { "Dark", "Light" };
    public string[] AccentColors => new[]
    {
        "#5B8DEF", "#FF6B6B", "#4CAF50", "#9B59B6", "#FF9800", "#00BCD4"
    };

    public int ModeIndex
    {
        get => (int)Mode;
        set { var v = (RotationMode)value; if (v != Mode) Mode = v; }
    }

    public int ThemeIndex
    {
        get => Theme == "Light" ? 1 : 0;
        set { var v = value == 1 ? "Light" : "Dark"; if (v != Theme) Theme = v; }
    }

    private void AddGroup()
    {
        var name = NewGroupName.Trim();
        if (string.IsNullOrEmpty(name)) return;
        var members = NewGroupMembers.Split(new[] { ',', '，', '、', ' ' }, StringSplitOptions.RemoveEmptyEntries)
            .Select(m => m.Trim()).Where(m => m.Length > 0).ToList();
        Groups.Add(new DutyGroup { Name = name, Members = members });
        NewGroupName = string.Empty;
        NewGroupMembers = string.Empty;
    }

    private void RemoveGroup(DutyGroup? g)
    {
        if (g != null) Groups.Remove(g);
    }

    private void AddStudent()
    {
        var name = NewStudentName.Trim();
        if (string.IsNullOrEmpty(name)) return;
        Students.Add(new Student { Name = name });
        NewStudentName = string.Empty;
    }

    private void RemoveStudent(Student? s)
    {
        if (s != null) Students.Remove(s);
    }

    private void AddTask()
    {
        Tasks.Add(new DutyTaskItem { Name = "新任务", Icon = "📌", Color = "#62CDFF" });
    }

    private void RemoveTask(DutyTaskItem? t)
    {
        if (t != null) Tasks.Remove(t);
    }

    /// <summary>自动保存：任何设置变更立即写入配置文件并刷新灵动岛</summary>
    private void AutoSave()
    {
        if (_suppressAutoSave) return;
        Save();
    }

    private void Save()
    {
        var cfg = _config.Config;
        cfg.ClassName = ClassName;
        cfg.Mode = Mode;
        cfg.StudentsPerDay = StudentsPerDay;
        cfg.StartDate = (StartDate ?? DateTime.Today).ToString("yyyy-MM-dd");
        cfg.SkipWeekend = SkipWeekend;
        cfg.Theme = Theme;
        cfg.AccentColor = AccentColor;
        cfg.ShowCountdown = ShowCountdown;
        cfg.CountdownTitle = CountdownTitle;
        cfg.CountdownDate = (CountdownDate ?? DateTime.Today.AddMonths(1)).ToString("yyyy-MM-dd");
        cfg.ShowWeather = ShowWeather;
        cfg.WeatherAutoLocate = WeatherAutoLocate;
        cfg.WeatherCity = WeatherCity;
        cfg.WeatherText = WeatherText;
        cfg.ReminderEnabled = ReminderEnabled;
        cfg.ReminderTime = ReminderTime;
        cfg.ReminderDuration = ReminderDuration;
        cfg.AnimationsEnabled = AnimationsEnabled;
        cfg.IslandScale = _islandScale;
        cfg.IslandWidthScale = _islandWidthScale;
        cfg.IslandHeightScale = _islandHeightScale;
        cfg.UseGroups = UseGroups;
        cfg.Groups = Groups.ToList();
        cfg.Students = Students.ToList();
        cfg.Tasks = Tasks.ToList();
        _config.Save();
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    private void OnPropertyChanged([CallerMemberName] string? name = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));

    private bool Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return false;
        field = value;
        OnPropertyChanged(name);
        return true;
    }
}

public class RelayCommand : ICommand
{
    private readonly Action _execute;
    public RelayCommand(Action execute) => _execute = execute;
    public event EventHandler? CanExecuteChanged { add { } remove { } }
    public bool CanExecute(object? parameter) => true;
    public void Execute(object? parameter) => _execute();
}

public class RelayCommand<T> : ICommand
{
    private readonly Action<T?> _execute;
    public RelayCommand(Action<T?> execute) => _execute = execute;
    public event EventHandler? CanExecuteChanged { add { } remove { } }
    public bool CanExecute(object? parameter) => true;
    public void Execute(object? parameter) => _execute((T?)parameter);
}
