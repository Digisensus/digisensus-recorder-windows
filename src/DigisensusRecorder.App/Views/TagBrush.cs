using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace DigisensusRecorder.App;

public sealed class TagBrush : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        Palette.TagBrush(value as string ?? "");

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => DependencyProperty.UnsetValue;
}
