using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace AutoMouse.Localization;

/// <summary>A single language pack: culture id, self-display name, and the key→value table.
/// Values may contain {0}/{1} placeholders filled by LocalizationService.T.</summary>
public sealed class LanguagePack
{
    [JsonPropertyName("culture")] public string Culture { get; set; } = "";
    [JsonPropertyName("displayName")] public string DisplayName { get; set; } = "";
    [JsonPropertyName("keys")] public Dictionary<string, string> Keys { get; set; } = new();
}
