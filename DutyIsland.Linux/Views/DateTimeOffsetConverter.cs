using System.Globalization;
using Avalonia.Data.Converters;

namespace DutyIsland.Views;

/// <summary>
/// DatePicker.SelectedDate 是 DateTimeOffset?，视图模型里用的是 DateTime / DateTime?。
/// 少了这层转换，Avalonia 会在界面上直接抛 InvalidCastException，
/// 日期选择器就变成一片红色报错（原版在 Linux 上的实际表现）。
/// </summary>
public sealed class DateTimeOffsetConverter : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        return value switch
        {
            DateTime dt => new DateTimeOffset(DateTime.SpecifyKind(dt, DateTimeKind.Local)),
            DateTimeOffset dto => dto,
            _ => null
        };
    }

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        return value switch
        {
            DateTimeOffset dto => dto.DateTime,
            DateTime dt => dt,
            _ => null
        };
    }
}
