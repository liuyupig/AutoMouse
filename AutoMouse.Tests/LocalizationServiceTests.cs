using System.ComponentModel;
using AutoMouse.Localization;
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
    public void SetCulture_Raises_PropertyChanged_For_Item()
    {
        var svc = NewService();
        string? hit = null;
        ((INotifyPropertyChanged)svc).PropertyChanged += (_, e) => hit = e.PropertyName;
        svc.SetCulture("zh-CN");
        Assert.Equal("Item", hit);
    }

    [Fact]
    public void Unknown_Culture_Falls_Back_To_En_Quietly()
    {
        var svc = NewService();
        svc.SetCulture("klingon");
        Assert.Equal("Idle (F9 Record · F10 Play · F12 Emergency Stop)", svc["status.idle"]);
    }
}
