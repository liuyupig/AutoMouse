using AutoMouse.Persistence;
using Xunit;

namespace AutoMouse.Tests;

public class RecentScriptsStoreTests : IDisposable
{
    private readonly string _tempRoot;
    public RecentScriptsStoreTests()
    {
        _tempRoot = Path.Combine(Path.GetTempPath(), "AutoMouseTest_" + Guid.NewGuid().ToString("N"));
        RecentScriptsStore.AppDataRoot = _tempRoot;
    }
    public void Dispose() { if (Directory.Exists(_tempRoot)) Directory.Delete(_tempRoot, true); }

    [Fact]
    public void MergePath_Dedupes_And_Puts_First()
    {
        var current = new List<string> { "a", "b", "c" };
        Assert.Equal(new[] { "b", "a", "c" }, RecentScriptsStore.MergePath(current, "b"));
    }

    [Fact]
    public void MergePath_Caps_At_50()
    {
        var current = Enumerable.Range(0, 50).Select(i => "p" + i).ToList();
        var result = RecentScriptsStore.MergePath(current, "new");
        Assert.Equal(50, result.Count);
        Assert.Equal("new", result[0]);
    }

    [Fact]
    public void AddPath_Persists_And_Loads_MostRecentFirst()
    {
        RecentScriptsStore.AddPath("x.json");
        RecentScriptsStore.AddPath("y.json");
        Assert.Equal(new[] { "y.json", "x.json" }, RecentScriptsStore.LoadPaths());
    }

    [Fact]
    public void RemovePath_Removes_Entry()
    {
        RecentScriptsStore.AddPath("a.json");
        RecentScriptsStore.AddPath("b.json");
        RecentScriptsStore.RemovePath("a.json");
        Assert.Equal(new[] { "b.json" }, RecentScriptsStore.LoadPaths());
    }

    [Fact]
    public void LoadPaths_Empty_When_No_File() => Assert.Empty(RecentScriptsStore.LoadPaths());
}
