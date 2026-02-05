using System;
using System.Globalization;
using System.Windows.Data;

namespace TvWatchlistApp
{
    public class SymbolInitialConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            if (value is string text && text.Length > 0)
            {
                return text.Substring(0, 1).ToUpperInvariant();
            }

            return "?";
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        {
            throw new NotSupportedException();
        }
    }
}
