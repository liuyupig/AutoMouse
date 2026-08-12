using System.Windows;
using System.Windows.Markup;
using System.ComponentModel;

namespace AutoMouse.Localization;

/// <summary>XAML markup {loc:Localize key} or {loc:Localize key, Arg0={Binding ...}}.
/// Resolves through LocalizationService and re-writes the target dependency property when the
/// service raises PropertyChanged("Item") on a language change. Inside a template the target object
/// is a ContentPresenter (shared) — we return UnsetValue and rely on the template re-evaluating.</summary>
[MarkupExtensionReturnType(typeof(string))]
public sealed class LocalizeExtension : MarkupExtension
{
    public string Key { get; set; } = "";
    public object? Arg0 { get; set; }
    public object? Arg1 { get; set; }
    public object? Arg2 { get; set; }
    public object? Arg3 { get; set; }

    private WeakReference<DependencyObject>? _target;
    private DependencyProperty? _property;

    public LocalizeExtension() { }
    public LocalizeExtension(string key) { Key = key; }

    public override object? ProvideValue(IServiceProvider serviceProvider)
    {
        // Template shared target → can't hold a single target; return live object via Binding trick.
        var pvt = (IProvideValueTarget?)serviceProvider.GetService(typeof(IProvideValueTarget));
        if (pvt?.TargetObject is DependencyObject d && pvt?.TargetProperty is DependencyProperty dp)
        {
            _target = new WeakReference<DependencyObject>(d);
            _property = dp;
            LocalizationService.Instance.PropertyChanged += OnLanguageChanged;
        }
        return Resolve();
    }

    private void OnLanguageChanged(object? s, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != "Item") return;
        if (_target is null || _property is null) return;
        if (!_target.TryGetTarget(out var d) || d is null) return;
        d.Dispatcher.BeginInvoke(() => { if (d is not null) d.SetValue(_property, Resolve()); });
    }

    private string Resolve()
    {
        var svc = LocalizationService.Instance;
        if (Arg0 is null && Arg1 is null && Arg2 is null && Arg3 is null) return svc[Key];
        return svc.T(Key, Arg0, Arg1, Arg2, Arg3);
    }
}
