using System;
using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace FlightPerf.App.Converters
{
    /// <summary>
    /// 数值输入双向转换。Convert 按 ConverterParameter 指定的小数位格式化,
    /// ConvertBack 解析失败时返回 Binding.DoNothing,避免把非法文本写进模型。
    /// </summary>
    public sealed class NumConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            if (value == null) { return ""; }
            double d;
            try { d = System.Convert.ToDouble(value, CultureInfo.InvariantCulture); }
            catch { return ""; }
            if (double.IsNaN(d) || double.IsInfinity(d)) { return "—"; }
            int dec = 1;
            if (parameter != null) { int.TryParse(parameter.ToString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out dec); }
            if (dec < 0) { dec = 0; }
            return d.ToString("F" + dec.ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture);
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        {
            string s = value as string;
            if (string.IsNullOrEmpty(s)) { return Binding.DoNothing; }
            s = s.Trim().Replace(" ", "");
            if (s.Length == 0) { return Binding.DoNothing; }
            double d;
            if (!double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out d))
            {
                if (!double.TryParse(s, NumberStyles.Float, culture, out d))
                {
                    return Binding.DoNothing;
                }
            }
            return d;
        }
    }

    /// <summary>布尔取反后再转 Visibility:true → Collapsed,false → Visible。</summary>
    public sealed class NotBoolToVisibilityConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            bool b = value is bool && (bool)value;
            return b ? Visibility.Collapsed : Visibility.Visible;
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        {
            return Binding.DoNothing;
        }
    }

    /// <summary>整数输入转换:四舍五入到整数。</summary>
    public sealed class IntConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            if (value == null) { return ""; }
            double d;
            try { d = System.Convert.ToDouble(value, CultureInfo.InvariantCulture); }
            catch { return ""; }
            if (double.IsNaN(d) || double.IsInfinity(d)) { return "—"; }
            return d.ToString("F0", CultureInfo.InvariantCulture);
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        {
            string s = value as string;
            if (string.IsNullOrEmpty(s)) { return Binding.DoNothing; }
            s = s.Trim().Replace(" ", "");
            if (s.Length == 0) { return Binding.DoNothing; }
            double d;
            if (!double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out d))
            {
                if (!double.TryParse(s, NumberStyles.Float, culture, out d))
                {
                    return Binding.DoNothing;
                }
            }
            return Math.Round(d);
        }
    }
}
