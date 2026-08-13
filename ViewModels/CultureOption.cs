namespace AutoMouse.ViewModels;

/// <summary>One selectable language in the Play-toolbar dropdown. A real record (not a ValueTuple):
/// WPF ComboBox DisplayMemberPath/SelectedValuePath bind to *properties* by name, and ValueTuple's
/// Item1/Item2 are fields the binding engine can't resolve — so we project the service's tuple list
/// into these records at the VM layer.</summary>
public sealed record CultureOption(string Culture, string DisplayName);
