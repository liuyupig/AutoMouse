namespace AutoMouse.Localization;

/// <summary>Static facade for use in C# code (ViewModel Status, MessageBox, dialog filters).
/// Forwards to LocalizationService.Instance. Bind XAML via {loc:Localize ...} instead.</summary>
public static class Loc
{
    public static string T(string key) => LocalizationService.Instance[key];

    public static string T(string key, params object?[] args)
        => LocalizationService.Instance.T(key, args);
}
