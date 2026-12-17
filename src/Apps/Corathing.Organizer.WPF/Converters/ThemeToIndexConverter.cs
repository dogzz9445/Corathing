using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Data;

using Corathing.Contracts.Services;

namespace Corathing.Organizer.WPF.Converters;

[ValueConversion(typeof(ApplicationTheme), typeof(int))]
public sealed class ThemeToIndexConverter : IValueConverter
{
    // ComboBox 순서: 0 = Light, 1 = Dark, 2 = Neon
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
        => value switch
        {
            ApplicationTheme.Light => 0,
            ApplicationTheme.Dark => 1,
            ApplicationTheme.Neon => 2,
            _ => -1,
        };

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => value switch
        {
            0 => ApplicationTheme.Light,
            1 => ApplicationTheme.Dark,
            2 => ApplicationTheme.Neon,
            _ => System.Windows.Data.Binding.DoNothing,
        };
}
