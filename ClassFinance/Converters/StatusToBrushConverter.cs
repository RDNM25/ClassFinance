using System;
using System.Globalization;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;
using ClassFinance.Models;

namespace ClassFinance.Converters
{
    public class StatusToBrushConverter : IValueConverter
    {
        private static readonly SolidColorBrush Green = new(Color.FromRgb(0x16, 0x8A, 0x62));
        private static readonly SolidColorBrush Amber = new(Color.FromRgb(0xE1, 0x9A, 0x1A));
        private static readonly SolidColorBrush Red = new(Color.FromRgb(0xE3, 0x1E, 0x24));

        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            if (value is StatusTagihan s)
            {
                return s switch
                {
                    StatusTagihan.Lunas => ThemeBrush("StatusGreen", Green),
                    StatusTagihan.Proses => ThemeBrush("StatusAmber", Amber),
                    StatusTagihan.Sebagian => ThemeBrush("StatusAmber", Amber),
                    _ => ThemeBrush("StatusRed", Red)
                };
            }
            return ThemeBrush("StatusRed", Red);
        }

        private static SolidColorBrush ThemeBrush(string key, SolidColorBrush fallback) =>
            Application.Current?.TryFindResource(key) as SolidColorBrush ?? fallback;

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
            throw new NotSupportedException();
    }
}
