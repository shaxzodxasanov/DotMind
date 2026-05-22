// Tiny converter used by templates that should hide when their bound value is null.
using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace DotMind.Desktop.Controls;

public sealed class NullToVisibility : IValueConverter
{
    public static readonly NullToVisibility Instance = new();

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
        => value is null ? Visibility.Collapsed : Visibility.Visible;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => throw new NotSupportedException();
}
