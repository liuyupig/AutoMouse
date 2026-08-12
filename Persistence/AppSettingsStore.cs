using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace AutoMouse.Persistence;

public sealed class AppSettings
{
    public string DefaultSaveFolder { get; set; } = "";
    public string Language { get; set; } = "en";
}

/// <summary>Persists app settings (default save folder) at a fixed app-data location.</summary>
public static class AppSettingsStore
{
    internal static string AppDataRoot { get; set; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "AutoMouse");

    private static string FilePath => Path.Combine(AppDataRoot, "settings.json");

    internal static string DefaultScriptsFolder => Path.Combine(AppDataRoot, "Scripts");

    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    public static AppSettings Load()
    {
        Directory.CreateDirectory(AppDataRoot);
        if (!File.Exists(FilePath))
        {
            var def = new AppSettings { DefaultSaveFolder = DefaultScriptsFolder };
            Save(def);
            return def;
        }
        try
        {
            var s = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(FilePath))
                    ?? new AppSettings();
            if (string.IsNullOrWhiteSpace(s.DefaultSaveFolder)) s.DefaultSaveFolder = DefaultScriptsFolder;
            if (string.IsNullOrWhiteSpace(s.Language)) s.Language = "en";
            return s;
        }
        catch { return new AppSettings { DefaultSaveFolder = DefaultScriptsFolder }; }
    }

    public static void Save(AppSettings settings)
    {
        Directory.CreateDirectory(AppDataRoot);
        File.WriteAllText(FilePath, JsonSerializer.Serialize(settings, Options));
    }
}
