using AutoMouse.Persistence;
using Xunit;

namespace AutoMouse.Tests;

// Shares the "AppDataRoot" collection with AppSettingsLanguageTests: both redirect the static
// AppSettingsStore.AppDataRoot, so xUnit must run them serially to avoid cross-pollution.
[Collection("AppDataRoot")]
public class AppSettingsStoreTests : IDisposable
{
    private readonly string _tempRoot;
    public AppSettingsStoreTests()
    {
        _tempRoot = Path.Combine(Path.GetTempPath(), "AutoMouseTest_" + Guid.NewGuid().ToString("N"));
        AppSettingsStore.AppDataRoot = _tempRoot;
    }
    public void Dispose() { if (Directory.Exists(_tempRoot)) Directory.Delete(_tempRoot, true); }

    [Fact]
    public void Load_Creates_Default_When_Absent()
    {
        var s = AppSettingsStore.Load();
        Assert.Equal(AppSettingsStore.DefaultScriptsFolder, s.DefaultSaveFolder);
        Assert.True(File.Exists(Path.Combine(_tempRoot, "settings.json")));
    }

    [Fact]
    public void Save_Load_RoundTrip()
    {
        AppSettingsStore.Save(new AppSettings { DefaultSaveFolder = @"D:\MyScripts" });
        Assert.Equal(@"D:\MyScripts", AppSettingsStore.Load().DefaultSaveFolder);
    }
}
