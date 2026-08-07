using AutoMouse.Core;

namespace AutoMouse.Tests;

public class InputRecorderPauseTests
{
    [Fact]
    public void IsPaused_Defaults_False() => Assert.False(new InputRecorder().IsPaused);

    [Fact]
    public void Pause_Sets_IsPaused_True()
    {
        var r = new InputRecorder();
        r.Pause();
        Assert.True(r.IsPaused);
    }

    [Fact]
    public void Resume_Clears_IsPaused()
    {
        var r = new InputRecorder();
        r.Pause();
        r.Resume();
        Assert.False(r.IsPaused);
    }
}
