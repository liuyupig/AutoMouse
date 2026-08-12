using AutoMouse.Persistence;
using Xunit;

namespace AutoMouse.Tests;

// Shares the "AppDataRoot" collection with AppSettingsStoreTests and ExternalPackTests:
// all three redirect the static AppSettingsStore.AppDataRoot, so xUnit must run them serially
// to avoid cross-pollination between concurrent tests.
[Collection("AppDataRoot")]
public class AppSettingsLanguageTests
{
    [Fact]
    public void Default_Language_Is_En()
    {
        var s = new AppSettings();
        Assert.Equal("en", s.Language);
    }

    [Fact]
    public void Save_Load_RoundTrips_Language()
    {
        var dir = Path.Combine(Path.GetTempPath(), $"am-set-{Guid.NewGuid():N}");
        AppSettingsStore.AppDataRoot = dir;
        try
        {
            AppSettingsStore.Save(new AppSettings { Language = "zh-CN", DefaultSaveFolder = @"C:\x" });
            var loaded = AppSettingsStore.Load();
            Assert.Equal("zh-CN", loaded.Language);
            Assert.Equal(@"C:\x", loaded.DefaultSaveFolder);
        }
        finally
        {
            AppSettingsStore.AppDataRoot = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "AutoMouse");
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
        }
    }
}
