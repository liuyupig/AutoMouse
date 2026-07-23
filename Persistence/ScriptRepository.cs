using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using AutoMouse.Core;

namespace AutoMouse.Persistence;

public static class ScriptRepository
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    public static string ToJson(MacroScript script) => JsonSerializer.Serialize(script, Options);

    public static MacroScript FromJson(string json)
    {
        var script = JsonSerializer.Deserialize<MacroScript>(json) ?? new MacroScript();
        script.Steps ??= new List<ActionStep>();
        return script;
    }

    public static void Save(MacroScript script, string path) =>
        File.WriteAllText(path, ToJson(script));

    public static MacroScript Load(string path) => FromJson(File.ReadAllText(path));
}
