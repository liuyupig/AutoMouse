using System.Globalization;
using System.Linq;
using System.Windows.Data;

namespace AutoMouse.Localization;

/// <summary>Formats a localized template with bound arguments, for keys like op.nodeCount ("{0} nodes")
/// that need a runtime value. Used from XAML via an explicit MultiBinding:
/// <code>
/// &lt;MultiBinding Converter="{x:Static loc:LocalizeConverter.Instance}" ConverterParameter="op.nodeCount"&gt;
///     &lt;Binding Source="{x:Static loc:LocalizationService.Instance}" Path="[op.nodeCount]"/&gt;
///     &lt;Binding Path="Steps.Count"/&gt;
/// &lt;/MultiBinding&gt;
/// </code>
/// values[0] is the localized template (bound to the service indexer, so it re-resolves on language
/// switch); the rest are the args. ConverterParameter carries the key as a direct-lookup fallback.</summary>
public sealed class LocalizeConverter : IMultiValueConverter
{
    public static readonly LocalizeConverter Instance = new();

    public object Convert(object[] values, Type targetType, object? parameter, CultureInfo culture)
    {
        var key = parameter as string ?? "";
        // values[0] is the service-indexer template; if it hasn't resolved yet, fall back to a direct lookup.
        if (values.Length == 0 || Equals(values[0], System.Windows.DependencyProperty.UnsetValue))
            return LocalizationService.Instance[key];

        var template = values[0] as string;
        if (string.IsNullOrEmpty(template))
            return LocalizationService.Instance[key];

        // Drop the template (index 0) and any args that haven't resolved yet (UnsetValue sentinel).
        var args = values.Skip(1).Where(v => !Equals(v, System.Windows.DependencyProperty.UnsetValue)).ToArray();
        try { return args.Length == 0 ? template : string.Format(template, args); }
        catch (FormatException) { return template; }   // arg/placeholder mismatch — show raw template, don't throw in UI
    }

    public object[] ConvertBack(object? value, Type[] targetTypes, object? parameter, CultureInfo culture)
        => throw new NotSupportedException();
}
