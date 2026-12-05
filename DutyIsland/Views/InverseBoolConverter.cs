using System;
using System.Globalization;
using System.Windows.Data;

namespace DutyIsland.Views;

/// <summary>布尔取反转换器</summary>
public class InverseBoolConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        => value is bool b ? !b : true;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        => value is bool b ? !b : false;
}
