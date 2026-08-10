using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace AutoMouse.Persistence;

/// <summary>Stores the list of recently saved script paths (most-recent first, deduped, capped).</summary>
public static class RecentScriptsStore
{
    private const int MaxEntries = 50;

    internal static string AppDataRoot { get; set; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "AutoMouse");

    private static string FilePath => Path.Combine(AppDataRoot, "recent.json");

    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    public static List<string> LoadPaths()
    {
        if (!File.Exists(FilePath)) return new List<string>();
        try { return JsonSerializer.Deserialize<List<string>>(File.ReadAllText(FilePath)) ?? new(); }
        catch { return new List<string>(); }
    }

    public static void AddPath(string path)
    {
        Directory.CreateDirectory(AppDataRoot);
        SaveAll(MergePath(LoadPaths(), path));
    }

    public static void RemovePath(string path)
    {
        var current = LoadPaths();
        if (current.RemoveAll(p => p == path) > 0) SaveAll(current);
    }

    public static void SaveAll(List<string> paths) =>
        File.WriteAllText(FilePath, JsonSerializer.Serialize(paths, Options));

    /// <summary>Pure: dedupe (case-insensitive), move-to-front, cap at MaxEntries.</summary>
    internal static List<string> MergePath(List<string> current, string path)
    {
        var list = new List<string> { path };
        list.AddRange(current.Where(p => !string.Equals(p, path, StringComparison.OrdinalIgnoreCase)));
        return list.Count > MaxEntries ? list.Take(MaxEntries).ToList() : list;
    }
}
