using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Data;
using System.Windows.Markup;

namespace AutoMouse.Localization;

/// <summary>XAML markup {loc:Localize key} or {loc:Localize key, Arg0={Binding ...}}.
/// Resolves through LocalizationService and hot-switches on language change by returning a
/// Binding (single key) or MultiBinding (with args) bound to the service's string indexer [key].
/// Returning a binding — rather than capturing a single target — is what makes this work uniformly
/// across direct elements, Style setters, and DataTemplates: WPF applies the binding per element
/// instance, and refreshes all of them when SetCulture raises PropertyChanged("Item[]").</summary>
[MarkupExtensionReturnType(typeof(string))]
public sealed class LocalizeExtension : MarkupExtension
{
    public string Key { get; set; } = "";
    public object? Arg0 { get; set; }
    public object? Arg1 { get; set; }
    public object? Arg2 { get; set; }
    public object? Arg3 { get; set; }

    public LocalizeExtension() { }
    public LocalizeExtension(string key) { Key = key; }

    public override object ProvideValue(IServiceProvider serviceProvider)
        => BuildBinding().ProvideValue(serviceProvider);

    /// <summary>Builds the binding used to resolve this key. Exposed (internal) so tests can apply it
    /// via BindingOperations and assert resolution + live switching without a XAML compiler.</summary>
    internal BindingBase BuildBinding()
    {
        // No args → bind straight to the service indexer [Key]; refreshes when SetCulture raises "Item[]".
        if (Arg0 is null && Arg1 is null && Arg2 is null && Arg3 is null)
            return new Binding("[" + Key + "]") { Source = LocalizationService.Instance, Mode = BindingMode.OneWay };

        // With args → MultiBinding: values[0] is the localized template (bound, so it re-resolves on
        // switch), the rest are the args (each a Binding, or a literal wrapped as a constant Binding).
        var multi = new MultiBinding { Converter = LocalizeConverter.Instance, ConverterParameter = Key };
        multi.Bindings.Add(new Binding("[" + Key + "]") { Source = LocalizationService.Instance });
        if (Arg0 is not null) multi.Bindings.Add(ToBindingBase(Arg0));
        if (Arg1 is not null) multi.Bindings.Add(ToBindingBase(Arg1));
        if (Arg2 is not null) multi.Bindings.Add(ToBindingBase(Arg2));
        if (Arg3 is not null) multi.Bindings.Add(ToBindingBase(Arg3));
        return multi;
    }

    private static BindingBase ToBindingBase(object? value)
        => value is BindingBase b ? b : new Binding { Source = value, Mode = BindingMode.OneWay };
}

/// <summary>Formats the localized template (values[0]) with the trailing arg values, for
/// {loc:Localize key, Arg0=…}. The template binding re-resolves on language switch so formatted
/// output hot-switches too. ConverterParameter carries the key as a fallback for direct lookup.</summary>
public sealed class LocalizeConverter : IMultiValueConverter
{
    public static readonly LocalizeConverter Instance = new();

    public object Convert(object[] values, Type targetType, object? parameter, CultureInfo culture)
    {
        var key = parameter as string ?? "";
        // values[0] is the service-indexer template; if it hasn't resolved yet, fall back to a direct lookup.
        if (values.Length == 0 || Equals(values[0], DependencyProperty.UnsetValue))
            return LocalizationService.Instance[key];

        var template = values[0] as string;
        if (string.IsNullOrEmpty(template))
            return LocalizationService.Instance[key];

        // Drop the template (index 0) and any args that haven't resolved yet (UnsetValue sentinel).
        var args = values.Skip(1).Where(v => !Equals(v, DependencyProperty.UnsetValue)).ToArray();
        try { return args.Length == 0 ? template : string.Format(template, args); }
        catch (FormatException) { return template; }   // arg/placeholder mismatch — show raw template, don't throw in UI
    }

    public object[] ConvertBack(object? value, Type[] targetTypes, object? parameter, CultureInfo culture)
        => throw new NotSupportedException();
}
