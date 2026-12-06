using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Threading;
using DutyIsland.Models;
using DutyIsland.Services;

namespace DutyIsland.ViewModels;

public class IslandViewModel : INotifyPropertyChanged
{
    private readonly ConfigService _config;
    private readonly DutyService _duty;
    private readonly WeatherService _weather;
    private readonly DispatcherTimer _clock;
    private readonly DispatcherTimer _highlightTimer;

    private string _timeText = string.Empty;
    private string _dateShort = string.Empty;
    private string _weekText = string.Empty;
    private string _classText = string.Empty;
    private string _groupText = string.Empty;
    private string _countdownText = string.Empty;
    private string _weatherText = string.Empty;
    private string _weatherStatus = string.Empty;
    private int _currentIndex;
    private string _lastWeatherCity = string.Empty;

    public IslandViewModel(ConfigService config, DutyService duty, WeatherService weather)
    {
        _config = config;
        _duty = duty;
        _weather = weather;

        _clock = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
        _clock.Tick += (_, _) => UpdateTime();
        _clock.Start();

        // 每 6 秒切换一次高亮项
        _highlightTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(6) };
        _highlightTimer.Tick += (_, _) => RotateHighlight();
        _highlightTimer.Start();

        _config.ConfigChanged += Refresh;
        _weather.WeatherChanged += OnWeatherChanged;
        Refresh();
    }

    private void OnWeatherChanged()
    {
        UpdateWeather();
    }

    public ObservableCollection<DutyCard> Cards { get; } = new();

    public string TimeText { get => _timeText; set => Set(ref _timeText, value); }
    public string DateShort { get => _dateShort; set => Set(ref _dateShort, value); }
    public string WeekText { get => _weekText; set => Set(ref _weekText, value); }
    public string ClassText { get => _classText; set => Set(ref _classText, value); }
    public string GroupText { get => _groupText; set => Set(ref _groupText, value); }
    public string CountdownText { get => _countdownText; set => Set(ref _countdownText, value); }
    public string WeatherText { get => _weatherText; set => Set(ref _weatherText, value); }
    public string WeatherStatus { get => _weatherStatus; set => Set(ref _weatherStatus, value); }

    public Visibility CountdownVisibility =>
        _config.Config.ShowCountdown ? Visibility.Visible : Visibility.Collapsed;
    public Visibility WeatherVisibility =>
        _config.Config.ShowWeather ? Visibility.Visible : Visibility.Collapsed;
    public Visibility GroupVisibility =>
        !string.IsNullOrEmpty(_groupText) ? Visibility.Visible : Visibility.Collapsed;

    public void Refresh()
    {
        _classText = _config.Config.ClassName;
        var dutyToday = _duty.GetDuty(DateTime.Today);
        GroupText = _config.Config.UseGroups && !string.IsNullOrEmpty(dutyToday.GroupName)
            ? $"👥 {dutyToday.GroupName}" : string.Empty;
        OnPropertyChanged(nameof(GroupVisibility));
        RebuildCards();
        UpdateCountdown();
        UpdateWeather();
        UpdateTime();
        OnPropertyChanged(nameof(ClassText));
        OnPropertyChanged(nameof(CountdownVisibility));
        OnPropertyChanged(nameof(WeatherVisibility));

        // 城市变化或定位模式变化时自动重新获取天气
        var cfg = _config.Config;
        var key = cfg.WeatherAutoLocate ? "__auto__" : cfg.WeatherCity;
        if (!string.IsNullOrWhiteSpace(key) && key != _lastWeatherCity)
        {
            _lastWeatherCity = key;
            _ = _weather.RefreshAsync(cfg.WeatherAutoLocate ? null : cfg.WeatherCity, cfg.WeatherAutoLocate);
        }
    }

    private void RebuildCards()
    {
        Cards.Clear();
        var cfg = _config.Config;
        var students = _duty.GetDuty(DateTime.Today).Students;
        var taskCount = cfg.Tasks.Count;

        if (students.Count == 0)
        {
            Cards.Add(new DutyCard { ShortName = "今日无值日安排", IsCurrent = true });
            return;
        }

        for (int i = 0; i < taskCount; i++)
        {
            var task = cfg.Tasks[i];
            var student = students[i % students.Count].Name;
            Cards.Add(new DutyCard
            {
                ShortName = $"{task.Icon} {student}",
                TaskName = task.Name,
                StudentName = student,
                CardColor = ParseColor(task.Color, "#62CDFF"),
                IsCurrent = i == _currentIndex
            });
        }
    }

    private void RotateHighlight()
    {
        if (Cards.Count == 0) return;
        var old = _currentIndex;
        _currentIndex = (_currentIndex + 1) % Cards.Count;
        if (old < Cards.Count) Cards[old].IsCurrent = false;
        Cards[_currentIndex].IsCurrent = true;
    }

    private void UpdateTime()
    {
        var now = DateTime.Now;
        TimeText = now.ToString("HH:mm");
        DateShort = now.ToString("M/d");
        WeekText = now.ToString("dddd", new System.Globalization.CultureInfo("zh-CN"))
                      .Replace("星期", "周");
        UpdateCountdown();
    }

    private void UpdateCountdown()
    {
        var cfg = _config.Config;
        var days = _duty.GetCountdownDays();
        CountdownText = days > 0
            ? $"{cfg.CountdownTitle} {days}天"
            : days == 0 ? $"{cfg.CountdownTitle} 今天" : $"{cfg.CountdownTitle} 已过";
    }

    private void UpdateWeather()
    {
        var info = _weather.Current;
        WeatherText = info != null
            ? $"{info.Icon} {info.Temperature:0}°C {info.Description}"
            : "天气获取中...";
        WeatherStatus = info != null
            ? $"{info.DetailText} · {info.CityName} · {_weather.StatusText}"
            : _weather.StatusText;
    }

    public string ThemeAccentColor => _config.Config.AccentColor;

    private static System.Windows.Media.Color ParseColor(string hex, string fallback)
    {
        try
        {
            return (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(hex);
        }
        catch
        {
            return (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(fallback);
        }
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

public class DutyCard : INotifyPropertyChanged
{
    private bool _isCurrent;
    public string ShortName { get; set; } = string.Empty;
    public string TaskName { get; set; } = string.Empty;
    public string StudentName { get; set; } = string.Empty;
    public System.Windows.Media.Color CardColor { get; set; }
    public bool IsPreview { get; set; }

    public bool IsCurrent
    {
        get => _isCurrent;
        set
        {
            if (_isCurrent == value) return;
            _isCurrent = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsCurrent)));
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;
}
