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

/// <summary>成员列表转文本，如「张三、李四」；空列表显示提示</summary>
public class MembersTextConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value is System.Collections.IEnumerable list)
        {
            var names = new System.Collections.Generic.List<string>();
            foreach (var item in list)
                if (item != null && !string.IsNullOrWhiteSpace(item.ToString()))
                    names.Add(item.ToString()!);
            return names.Count > 0 ? string.Join("、", names) : "（无成员）";
        }
        return "（无成员）";
    }
    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        => System.Windows.Data.Binding.DoNothing;
}
