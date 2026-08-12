using System.Reflection;
using System.Text.Json;
using AutoMouse.Localization;
using Xunit;

namespace AutoMouse.Tests;

public class LanguagePackIOTests
{
    private static Stream? OpenEmbedded(string name)
    {
        // Resources live in the main AutoMouse assembly (where LanguagePack is defined),
        // not in the test assembly. Resolve via a type from that assembly.
        var asm = typeof(LanguagePack).Assembly;
        var full = asm.GetManifestResourceNames().FirstOrDefault(n => n.EndsWith(name, StringComparison.Ordinal));
        return full is null ? null : asm.GetManifestResourceStream(full);
    }

    [Fact]
    public void En_Pack_Is_Embedded_And_Deserializes()
    {
        using var s = OpenEmbedded("Localization.strings.en.json");
        Assert.NotNull(s);
        var pack = JsonSerializer.Deserialize<LanguagePack>(s!)!;
        Assert.Equal("en", pack.Culture);
        Assert.Equal("English", pack.DisplayName);
        Assert.True(pack.Keys.Count >= 69);
        Assert.Contains("status.idle", pack.Keys.Keys);
    }

    [Fact]
    public void Zh_Pack_Has_Matching_Keys()
    {
        using var en = OpenEmbedded("Localization.strings.en.json");
        using var zh = OpenEmbedded("Localization.strings.zh.json");
        var enPack = JsonSerializer.Deserialize<LanguagePack>(en!)!;
        var zhPack = JsonSerializer.Deserialize<LanguagePack>(zh!)!;
        Assert.Equal("zh-CN", zhPack.Culture);
        Assert.Equal("中文", zhPack.DisplayName);
        Assert.Equal(zhPack.Keys.Count, enPack.Keys.Count);
        var enKeys = new HashSet<string>(enPack.Keys.Keys);
        var zhKeys = new HashSet<string>(zhPack.Keys.Keys);
        Assert.Superset(enKeys, zhKeys);   // every zh key is in en
        Assert.Superset(zhKeys, enKeys);   // every en key is in zh → sets equal
    }
}
