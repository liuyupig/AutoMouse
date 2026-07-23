using AutoMouse.Core;
using Xunit;

namespace AutoMouse.Tests;

public class CoreModelsTests
{
    [Fact]
    public void ActionStep_Is_ValueEqual_Record()
    {
        var a = new ActionStep(ActionType.LeftClick, 10, 20, MouseButton.Left, null, null, null, 100);
        var b = new ActionStep(ActionType.LeftClick, 10, 20, MouseButton.Left, null, null, null, 100);
        Assert.Equal(a, b);
        Assert.True(a == b);
    }

    [Fact]
    public void MacroScript_Has_Sensible_Defaults()
    {
        var s = new MacroScript();
        Assert.Equal("Untitled", s.Name);
        Assert.Empty(s.Steps);
        Assert.Equal(1, s.LoopCount);
        Assert.Equal(1.0, s.SpeedMultiplier);
    }

    [Fact]
    public void RawEvent_Captures_Event_Fields()
    {
        var e = new RawEvent(RawEventType.LeftDown, 5, 6, 0, 12345L);
        Assert.Equal(RawEventType.LeftDown, e.Type);
        Assert.Equal(5, e.X);
        Assert.Equal(12345L, e.TimestampMs);
    }
}
