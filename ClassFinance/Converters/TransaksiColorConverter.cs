using System;
using System.Globalization;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;
using ClassFinance.Models;

namespace ClassFinance.Converters
{
    public class TransaksiColorConverter : IValueConverter
    {
        private static readonly SolidColorBrush Income = new(Color.FromRgb(0x16, 0x8A, 0x62));
        private static readonly SolidColorBrush Expense = new(Color.FromRgb(0xE3, 0x1E, 0x24));

        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            if (value is Transaksi t)
                return t.Type == JenisTransaksi.Masuk
                    ? ThemeBrush("IncomeColor", Income)
                    : ThemeBrush("ExpenseColor", Expense);
            return ThemeBrush("ExpenseColor", Expense);
        }

        private static SolidColorBrush ThemeBrush(string key, SolidColorBrush fallback) =>
            Application.Current?.TryFindResource(key) as SolidColorBrush ?? fallback;

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
            throw new NotSupportedException();
    }
}
