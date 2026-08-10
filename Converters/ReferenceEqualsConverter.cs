using System.Globalization;
using System.Windows.Data;

namespace AutoMouse.Converters;

/// <summary>Multi-value converter: true when values[0] and values[1] are the same instance.</summary>
/// <remarks>
/// Used to highlight the currently-selected step row in the flat play list without
/// requiring <see cref="Core.ActionStep"/> to implement INotifyPropertyChanged.
/// </remarks>
public sealed class ReferenceEqualsConverter : IMultiValueConverter
{
    public object Convert(object[] values, Type targetType, object? parameter, CultureInfo culture)
    {
        if (values.Length < 2) return false;
        return ReferenceEquals(values[0], values[1]);
    }

    public object[] ConvertBack(object value, Type[] targetTypes, object? parameter, CultureInfo culture)
        => throw new NotSupportedException();
}
