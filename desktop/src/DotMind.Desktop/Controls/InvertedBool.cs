using System.Globalization;
using System.Windows.Data;

namespace DotMind.Desktop.Controls;

public sealed class InvertedBool : IValueConverter
{
    public static readonly InvertedBool Instance = new();

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
        => value is bool b ? !b : true;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => value is bool b ? !b : false;
}
