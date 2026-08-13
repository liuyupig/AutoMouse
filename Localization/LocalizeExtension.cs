using System.Windows.Data;
using System.Windows.Markup;

namespace AutoMouse.Localization;

/// <summary>XAML markup {loc:Localize key}. Resolves through LocalizationService and hot-switches on
/// language change by returning a Binding against the service's string indexer [key]. Returning a
/// binding — rather than capturing a single target — is what makes this work uniformly across direct
/// elements, Style setters, and DataTemplates: WPF applies the binding per element instance, and
/// refreshes all of them when SetCulture raises PropertyChanged("Item[]").
///
/// Key-only by design: a MarkupExtension's CLR property cannot receive a {Binding} in XAML (WPF can
/// only bind to a DependencyProperty, and MarkupExtension cannot derive from DependencyObject), so an
/// Arg0={Binding} syntax throws XamlParseException at template load. For a key with bound arguments
/// (e.g. "{0} nodes"), use a MultiBinding with <see cref="LocalizeConverter"/> directly in XAML —
/// see op.nodeCount in MainWindow.xaml.</summary>
[MarkupExtensionReturnType(typeof(string))]
public sealed class LocalizeExtension : MarkupExtension
{
    public string Key { get; set; } = "";

    public LocalizeExtension() { }
    public LocalizeExtension(string key) { Key = key; }

    public override object ProvideValue(IServiceProvider serviceProvider)
        => BuildBinding().ProvideValue(serviceProvider);

    /// <summary>The binding used to resolve this key: the service indexer [Key], refreshed on "Item[]".
    /// Exposed (internal) so tests can apply it via BindingOperations and assert resolution + switching.</summary>
    internal BindingBase BuildBinding()
        => new Binding("[" + Key + "]") { Source = LocalizationService.Instance, Mode = BindingMode.OneWay };
}
