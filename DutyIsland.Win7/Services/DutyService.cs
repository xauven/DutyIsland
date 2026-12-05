using DutyIsland.Models;

namespace DutyIsland.Services;

public class DutyService
{
    private readonly ConfigService _configService;

    public DutyService(ConfigService configService)
    {
        _configService = configService;
    }

    /// <summary>计算指定日期的值日生</summary>
    public DailyDuty GetDuty(DateTime date)
    {
        var cfg = _configService.Config;
        var dateKey = date.ToString("yyyy-MM-dd");

        if (cfg.Overrides.TryGetValue(dateKey, out var names) && names.Count > 0)
        {
            var manualStudents = names
                .Select(n => new Student { Name = n })
                .ToList();
            return new DailyDuty { Date = date, Students = manualStudents, IsManual = true };
        }

        var isRest = cfg.SkipWeekend && (date.DayOfWeek == DayOfWeek.Saturday || date.DayOfWeek == DayOfWeek.Sunday);
        if (isRest)
            return new DailyDuty { Date = date, IsRestDay = true };

        var enabled = cfg.Students.Where(s => s.Enabled).ToList();
        if (enabled.Count == 0)
            return new DailyDuty { Date = date };

        if (!DateTime.TryParse(cfg.StartDate, out var start))
            start = date;

        var perDay = Math.Max(1, Math.Min(cfg.StudentsPerDay, enabled.Count));
        int index;

        switch (cfg.Mode)
        {
            case RotationMode.Weekly:
            {
                var weeks = (int)Math.Floor((date.Date - start.Date).TotalDays / 7);
                index = PositiveMod(weeks * perDay, enabled.Count);
                break;
            }
            case RotationMode.WeeklyByDay:
            {
                var weeks = (int)Math.Floor((date.Date - start.Date).TotalDays / 7);
                var dayIndex = ((int)date.DayOfWeek + 6) % 7; // 周一=0
                index = PositiveMod((weeks * 5 + dayIndex) * perDay, enabled.Count);
                break;
            }
            default:
            {
                var days = (int)(date.Date - start.Date).TotalDays;
                if (cfg.SkipWeekend)
                    days = CountWorkDays(start.Date, date.Date);
                index = PositiveMod(days * perDay, enabled.Count);
                break;
            }
        }

        var students = new List<Student>();
        for (int i = 0; i < perDay; i++)
            students.Add(enabled[PositiveMod(index + i, enabled.Count)]);

        return new DailyDuty { Date = date, Students = students };
    }

    /// <summary>计算倒计日天数（目标日期 - 今天）</summary>
    public int GetCountdownDays()
    {
        var cfg = _configService.Config;
        if (!DateTime.TryParse(cfg.CountdownDate, out var target))
            return 0;
        return (target.Date - DateTime.Today).Days;
    }

    /// <summary>获取接下来 n 天的值日安排</summary>
    public List<DailyDuty> GetUpcoming(int days, DateTime? from = null)
    {
        var start = (from ?? DateTime.Today).Date;
        var result = new List<DailyDuty>();
        var offset = 0;
        while (result.Count < days && offset < 60)
        {
            var d = start.AddDays(offset++);
            if (_configService.Config.SkipWeekend &&
                (d.DayOfWeek == DayOfWeek.Saturday || d.DayOfWeek == DayOfWeek.Sunday))
                continue;
            result.Add(GetDuty(d));
        }
        return result;
    }

    private static int PositiveMod(int a, int b)
    {
        var r = a % b;
        return r < 0 ? r + b : r;
    }

    private static int CountWorkDays(DateTime start, DateTime end)
    {
        if (end < start) return 0;
        var count = 0;
        for (var d = start.Date; d < end; d = d.AddDays(1))
            if (d.DayOfWeek != DayOfWeek.Saturday && d.DayOfWeek != DayOfWeek.Sunday)
                count++;
        return count;
    }
}
