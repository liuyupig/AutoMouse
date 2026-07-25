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

    [Fact]
    public void Rect_Fields_Default_Null_And_Round_Trip_Through_Record_Equality()
    {
        var a = new ActionStep(ActionType.LeftClick, 5, 6, MouseButton.Left, null, null, null, 0);
        Assert.Null(a.Width);
        Assert.Null(a.Height);
        Assert.Null(a.DragEndWidth);
        Assert.Null(a.DragEndHeight);

        var b = new ActionStep(ActionType.LeftClick, 5, 6, MouseButton.Left, null, null, null, 0,
                              width: 24, height: 24);
        var copy = b with { };
        Assert.Equal(b, copy);          // record value equality includes new fields
        Assert.NotEqual(a, b);          // null != 24
        Assert.Equal(24, b.Width);
    }

    [Fact]
    public void DelayMaxMs_And_MoveMode_Default_Null()
    {
        var a = new ActionStep(ActionType.LeftClick, 1, 2, MouseButton.Left, null, null, null, 0);
        Assert.Null(a.DelayMaxMs);
        Assert.Null(a.MoveMode);
    }

    [Fact]
    public void New_Fields_Participate_In_Record_Equality()
    {
        var b = new ActionStep(ActionType.LeftClick, 1, 2, MouseButton.Left, null, null, null, 0,
                              delayMaxMs: 300, moveMode: MoveMode.Straight);
        Assert.Equal(b, b with { });
        Assert.Equal(300, b.DelayMaxMs);
        Assert.Equal(MoveMode.Straight, b.MoveMode);

        var plain = new ActionStep(ActionType.LeftClick, 1, 2, MouseButton.Left, null, null, null, 0);
        Assert.NotEqual(plain, b); // null != 设置值
    }
}
