using System;
using System.Globalization;
using System.Windows.Data;
using System.Windows.Media;

namespace TvWatchlistApp
{
    public sealed class SymbolColorToBrushConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            var color = value is int i ? i : 0;
            return color switch
            {
                1 => new SolidColorBrush(Color.FromRgb(0xE5, 0x4B, 0x4B)),
                2 => new SolidColorBrush(Color.FromRgb(0xF2, 0xC3, 0x3C)),
                3 => new SolidColorBrush(Color.FromRgb(0x3E, 0xB4, 0x6E)),
                4 => new SolidColorBrush(Color.FromRgb(0xF2, 0x8C, 0x38)),
                5 => new SolidColorBrush(Color.FromRgb(0x3D, 0x7D, 0xFF)),
                6 => new SolidColorBrush(Color.FromRgb(0xD7, 0x5A, 0xC7)),
                _ => new SolidColorBrush(Color.FromRgb(0x9A, 0x9A, 0x9A))
            };
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
            => throw new NotSupportedException();
    }

    public sealed class SymbolColorToOpacityConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            var color = value is int i ? i : 0;
            return color == 0 ? 0.35 : 1.0;
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
            => throw new NotSupportedException();
    }
}
