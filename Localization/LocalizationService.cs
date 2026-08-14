using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text.Json;

namespace AutoMouse.Localization;

/// <summary>Singleton INPC localization source. Loads built-in embedded JSON packs plus (Task 3)
/// external packs from the langs folder next to the exe. Lookups fall back to "en" then to the key itself.
/// Raises PropertyChanged("Item[]") on SetCulture — the WPF sentinel that refreshes every [key]
/// indexer binding, so all {loc:Localize} targets re-resolve. Works in Style setters and DataTemplates
/// because LocalizeExtension returns bindings (applied per element), not captured targets.
/// UI-thread affinity: not thread-safe; call SetCulture/lookups from the UI thread (WPF single-thread model).</summary>
public sealed class LocalizationService : INotifyPropertyChanged
{
    public const string FallbackCulture = "en";

    private readonly Dictionary<string, LanguagePack> _packs = new();   // cultureId -> pack (external overrides built-in)
    private string _current = FallbackCulture;

    public static LocalizationService Instance { get; } = new();

    public string CurrentCulture => _current;

    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>Load built-in embedded packs. External packs are merged in by ReloadExternal (Task 3).</summary>
    public void Initialize()
    {
        _packs.Clear();
        foreach (var name in Assembly.GetExecutingAssembly().GetManifestResourceNames()
                     .Where(n => n.StartsWith("AutoMouse.Localization.strings.", StringComparison.Ordinal)))
            LoadEmbedded(name);
        if (!_packs.ContainsKey(FallbackCulture))
            throw new InvalidDataException("Built-in English pack missing.");
    }

    private void LoadEmbedded(string resourceName)
    {
        using var s = Assembly.GetExecutingAssembly().GetManifestResourceStream(resourceName);
        if (s is null) return;
        var pack = JsonSerializer.Deserialize<LanguagePack>(s);
        if (pack is not null && !string.IsNullOrWhiteSpace(pack.Culture))
            _packs[pack.Culture] = pack;   // external overwrites built-in if same culture
    }

    public string this[string key]
    {
        get
        {
            if (Resolve(_current, key, out var v)) return v!;
            if (_current != FallbackCulture && Resolve(FallbackCulture, key, out v)) return v!;
            return key;
        }
    }

    public string T(string key, params object?[] args)
    {
        var raw = this[key];
        return args is null || args.Length == 0 ? raw : string.Format(raw, args);
    }

    public void SetCulture(string cultureId)
    {
        var id = _packs.ContainsKey(cultureId) ? cultureId : FallbackCulture;
        if (id == _current) return;
        _current = id;
        OnPropertyChanged(nameof(CurrentCulture));
        OnPropertyChanged("Item[]");   // WPF sentinel: refresh every [key] indexer binding → all {loc:Localize} re-resolve
    }

    private bool Resolve(string culture, string key, out string? value)
    {
        value = null;
        return _packs.TryGetValue(culture, out var pack) && pack.Keys.TryGetValue(key, out value);
    }

    /// <summary>外部语言包目录：exe 同级的 langs 文件夹(便携式——拷走整个软件目录即带走语言)。
    /// internal set 仅供测试重定向；运行路径只读不写。</summary>
    internal static string LangDir { get; set; } =
        Path.Combine(AppContext.BaseDirectory, "langs");

    public IReadOnlyList<(string Culture, string DisplayName)> AvailableCultures
        => _packs.Values.Select(p => (p.Culture, p.DisplayName)).OrderBy(t => t.Culture).ToList();

    /// <summary>Scan the langs folder next to the exe (*.json) and merge (external overrides built-in same culture).</summary>
    public void ReloadExternal()
    {
        if (!Directory.Exists(LangDir)) return;
        foreach (var f in Directory.GetFiles(LangDir, "*.json"))
        {
            try
            {
                var pack = JsonSerializer.Deserialize<LanguagePack>(File.ReadAllText(f));
                if (pack is not null && !string.IsNullOrWhiteSpace(pack.Culture))
                    _packs[pack.Culture] = pack;
            }
            catch { /* skip malformed external pack */ }
        }
        // ensure current culture still valid; if its pack got replaced it stays (id unchanged)
    }

    /// <summary>Validate + copy to langs/{culture}.json, then merge directly into _packs.
    /// Returns false on invalid file (missing culture, empty keys, or parse failure).</summary>
    public bool ImportLanguage(string sourcePath)
    {
        try
        {
            var pack = JsonSerializer.Deserialize<LanguagePack>(File.ReadAllText(sourcePath));
            if (pack is null || string.IsNullOrWhiteSpace(pack.Culture) || pack.Keys.Count == 0)
                return false;
            Directory.CreateDirectory(LangDir);
            File.Copy(sourcePath, Path.Combine(LangDir, pack.Culture + ".json"), overwrite: true);
            _packs[pack.Culture] = pack;
            return true;
        }
        catch { return false; }
    }

    /// <summary>Write a translation template: the en pack's keys with all values blanked.
    /// Culture/DisplayName are left empty on purpose — a non-empty culture here would risk
    /// overwriting the built-in en fallback pack if a translator imported the template unedited.
    /// ImportLanguage rejects an empty culture, forcing the translator to fill in their own.</summary>
    public void ExportTemplate(string destPath)
    {
        if (!_packs.TryGetValue(FallbackCulture, out var en))
            throw new InvalidOperationException("English pack missing.");
        var tpl = new LanguagePack
        {
            Culture = "",
            DisplayName = "",
            Keys = en.Keys.ToDictionary(k => k.Key, _ => "")
        };
        var dir = Path.GetDirectoryName(destPath);
        if (!string.IsNullOrEmpty(dir))
            Directory.CreateDirectory(dir);
        File.WriteAllText(destPath, JsonSerializer.Serialize(tpl, new JsonSerializerOptions { WriteIndented = true }));
    }

    private void OnPropertyChanged([CallerMemberName] string? name = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
