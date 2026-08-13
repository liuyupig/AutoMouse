using System.ComponentModel;
using System.IO;
using System.Text.Json;
using AutoMouse.Localization;
using AutoMouse.Persistence;
using Xunit;

namespace AutoMouse.Tests;

public class LocalizationServiceTests
{
    private static LocalizationService NewService()
    {
        var svc = new LocalizationService();
        svc.Initialize();   // loads built-in en/zh
        return svc;
    }

    [Fact]
    public void Indexer_Returns_En_By_Default()
    {
        var svc = NewService();
        Assert.Equal("Idle (F9 Record · F10 Play · F12 Emergency Stop)", svc["status.idle"]);
    }

    [Fact]
    public void SetCulture_Switches_Lookup()
    {
        var svc = NewService();
        svc.SetCulture("zh-CN");
        Assert.Contains("空闲", svc["status.idle"]);
    }

    [Fact]
    public void Missing_Key_Returns_Key_Itself()
    {
        var svc = NewService();
        svc.SetCulture("zh-CN");
        // zh→en fallback path (this[key] second if) cannot be exercised with the
        // built-in packs: T1's contract pins en/zh key sets equal (69/69), so
        // every key resolves in both cultures. That branch only fires when a
        // translation is missing — covered by T3's external-pack tests.
        Assert.Equal("no.such.key", svc["no.such.key"]);
    }

    [Fact]
    public void T_Formats_Placeholders()
    {
        var svc = NewService();
        Assert.Equal("Recording · 3 steps captured", svc.T("status.recording", 3));
        Assert.Equal("Playing «op» · step 2/5 (loop 1)",
            svc.T("status.playing", "op", 2, 5, 1));
    }

    [Fact]
    public void SetCulture_Raises_Indexer_Refresh_And_CurrentCulture()
    {
        var svc = NewService();
        var names = new List<string?>();
        ((INotifyPropertyChanged)svc).PropertyChanged += (_, e) => names.Add(e.PropertyName);
        svc.SetCulture("zh-CN");
        // "Item[]" is the WPF sentinel that refreshes every [key] indexer binding — the hook
        // LocalizeExtension relies on for hot-switching. CurrentCulture is for direct bindings.
        Assert.Contains("Item[]", names);
        Assert.Contains(nameof(LocalizationService.CurrentCulture), names);
    }

    [Fact]
    public void Unknown_Culture_Falls_Back_To_En_Quietly()
    {
        var svc = NewService();
        svc.SetCulture("klingon");
        Assert.Equal("Idle (F9 Record · F10 Play · F12 Emergency Stop)", svc["status.idle"]);
    }
}

/// <summary>xUnit serializes tests in the same collection. AppSettingsStoreTests and ExternalPackTests
/// both redirect the shared static AppSettingsStore.AppDataRoot; running them concurrently corrupts
/// each other's temp paths. Pinning them to one collection removes the race without touching product code.</summary>
[Collection("AppDataRoot")]
public class ExternalPackTests
{
    private static string TempLangDir()
    {
        var dir = Path.Combine(Path.GetTempPath(), $"am-lang-{Guid.NewGuid():N}");
        Directory.CreateDirectory(dir);
        AppSettingsStore.AppDataRoot = dir;   // internal setter; redirects LangDir (= dir/langs)
        return dir;
    }

    // Brief's prose and LangDir implementation put packs at AppDataRoot/langs/{culture}.json;
    // the brief's verbatim test asserts used a bare dir/{culture}.json path that never matches
    // LangDir and would always fail. WritePackToLangs writes where ReloadExternal actually scans.
    private static void WritePackToLangs(string dir, string culture, string display, Dictionary<string, string> keys)
    {
        var langDir = Path.Combine(dir, "langs");
        Directory.CreateDirectory(langDir);
        var pack = new LanguagePack { Culture = culture, DisplayName = display, Keys = keys };
        File.WriteAllText(Path.Combine(langDir, culture + ".json"),
            JsonSerializer.Serialize(pack));
    }

    [Fact]
    public void External_Pack_Is_Loaded_And_Listed()
    {
        var dir = TempLangDir();
        try
        {
            WritePackToLangs(dir, "test", "Testish", new() { { "status.idle", "TEST-IDLE" } });
            var svc = new LocalizationService();
            svc.Initialize();
            svc.ReloadExternal();
            Assert.Contains(svc.AvailableCultures, c => c.Culture == "test" && c.DisplayName == "Testish");
            svc.SetCulture("test");
            Assert.Equal("TEST-IDLE", svc["status.idle"]);
        }
        finally
        {
            AppSettingsStore_AppDataRoot_Reset();
            if (dir is not null && Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public void ImportLanguage_Validates_And_Copies()
    {
        var dir = TempLangDir();
        try
        {
            var src = Path.Combine(Path.GetTempPath(), $"src-{Guid.NewGuid():N}.json");
            File.WriteAllText(src, JsonSerializer.Serialize(
                new LanguagePack { Culture = "tlh", DisplayName = "Klingon", Keys = new() { { "status.idle", "Qo'" } } }));
            var svc = new LocalizationService();
            svc.Initialize();
            Assert.True(svc.ImportLanguage(src));
            Assert.True(File.Exists(Path.Combine(dir, "langs", "tlh.json")));
            svc.ReloadExternal();
            svc.SetCulture("tlh");
            Assert.Equal("Qo'", svc["status.idle"]);
        }
        finally
        {
            AppSettingsStore_AppDataRoot_Reset();
            if (dir is not null && Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public void ImportLanguage_Rejects_Invalid()
    {
        var dir = TempLangDir();
        try
        {
            var src = Path.Combine(Path.GetTempPath(), $"bad-{Guid.NewGuid():N}.json");
            File.WriteAllText(src, "{ not json ");
            var svc = new LocalizationService();
            svc.Initialize();
            Assert.False(svc.ImportLanguage(src));
        }
        finally
        {
            AppSettingsStore_AppDataRoot_Reset();
            if (dir is not null && Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public void ExportTemplate_Writes_All_Keys_Empty()
    {
        var dest = Path.Combine(Path.GetTempPath(), $"tpl-{Guid.NewGuid():N}.json");
        try
        {
            var svc = new LocalizationService();
            svc.Initialize();
            svc.ExportTemplate(dest);
            var pack = JsonSerializer.Deserialize<LanguagePack>(File.ReadAllText(dest))!;
            Assert.Equal("", pack.Culture);
            Assert.True(pack.Keys.Count > 30);
            Assert.All(pack.Keys, kv => Assert.Equal("", kv.Value));
        }
        finally { if (File.Exists(dest)) File.Delete(dest); }
    }

    /// <summary>T2 leftover: this[key]'s second if (current→en fallback) is unreachable with built-in
    /// packs because T1 pins en/zh key sets equal. Cover it with an external partial pack: a culture
    /// that has some keys but not the requested one must fall back to the en value (not the key itself,
    /// not the de value), proving the current→en fallback branch actually fires.</summary>
    [Fact]
    public void Partial_External_Pack_Falls_Back_To_En_For_Missing_Keys()
    {
        var dir = TempLangDir();
        try
        {
            // de-DE pack only translates status.idle; status.pausedHint is absent → must resolve from en.
            WritePackToLangs(dir, "de-DE", "Deutsch",
                new() { { "status.idle", "Leer" } });
            var svc = new LocalizationService();
            svc.Initialize();
            svc.ReloadExternal();
            svc.SetCulture("de-DE");

            // Capture the expected en value from a separate instance so we don't mutate svc's culture.
            var expectedEn = new LocalizationService();
            expectedEn.Initialize();
            var enPausedHint = expectedEn["status.pausedHint"];

            // status.idle is present in de-DE → returns the de value (confirms de-DE pack is active).
            Assert.Equal("Leer", svc["status.idle"]);
            // status.pausedHint is NOT in de-DE but IS in en → must return the en value (fallback branch),
            // proving the current→en path resolves real translations rather than the key.
            Assert.NotEqual("status.pausedHint", svc["status.pausedHint"]);   // not the key
            Assert.Equal(enPausedHint, svc["status.pausedHint"]);             // but the en value
        }
        finally
        {
            AppSettingsStore_AppDataRoot_Reset();
            if (dir is not null && Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
        }
    }

    private static void AppSettingsStore_AppDataRoot_Reset()
        => AppSettingsStore.AppDataRoot =
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "AutoMouse");
}
