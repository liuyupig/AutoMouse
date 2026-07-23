using AutoMouse.Core;
using Xunit;

namespace AutoMouse.Tests;

public class EventAggregatorTests
{
    private static IReadOnlyList<ActionStep> Aggregate(params RawEvent[] events) =>
        EventAggregator.Aggregate(events);

    [Fact]
    public void Single_Left_Click_Becomes_LeftClick_With_Zero_Delay()
    {
        var steps = Aggregate(
            new RawEvent(RawEventType.LeftDown, 10, 10, 0, 0),
            new RawEvent(RawEventType.LeftUp, 10, 10, 0, 10));
        var s = Assert.Single(steps);
        Assert.Equal(ActionType.LeftClick, s.Type);
        Assert.Equal(10, s.X);
        Assert.Equal(0, s.DelayBeforeMs);
    }

    [Fact]
    public void Left_Drag_Becomes_Drag_Step()
    {
        var steps = Aggregate(
            new RawEvent(RawEventType.LeftDown, 10, 10, 0, 0),
            new RawEvent(RawEventType.LeftUp, 200, 200, 0, 200));
        var s = Assert.Single(steps);
        Assert.Equal(ActionType.Drag, s.Type);
        Assert.Equal(10, s.X);
        Assert.Equal(10, s.Y);
        Assert.Equal(200, s.DragEndX);
        Assert.Equal(200, s.DragEndY);
    }

    [Fact]
    public void Two_Close_Left_Clicks_Merge_To_DoubleClick()
    {
        var steps = Aggregate(
            new RawEvent(RawEventType.LeftDown, 10, 10, 0, 0),
            new RawEvent(RawEventType.LeftUp, 10, 10, 0, 10),
            new RawEvent(RawEventType.LeftDown, 11, 11, 0, 100),
            new RawEvent(RawEventType.LeftUp, 11, 11, 0, 110));
        var s = Assert.Single(steps);
        Assert.Equal(ActionType.DoubleClick, s.Type);
    }

    [Fact]
    public void Two_Far_Clicks_Stay_Two_LeftClicks_With_Delay()
    {
        var steps = Aggregate(
            new RawEvent(RawEventType.LeftDown, 10, 10, 0, 0),
            new RawEvent(RawEventType.LeftUp, 10, 10, 0, 10),
            new RawEvent(RawEventType.LeftDown, 500, 500, 0, 110),
            new RawEvent(RawEventType.LeftUp, 500, 500, 0, 120));
        Assert.Equal(2, steps.Count);
        Assert.All(steps, s => Assert.Equal(ActionType.LeftClick, s.Type));
        Assert.Equal(0, steps[0].DelayBeforeMs);
        Assert.Equal(110, steps[1].DelayBeforeMs); // up2(120) - up1(10): consistent per-step AbsTime convention
    }

    [Fact]
    public void Scroll_Event_Becomes_Scroll_Step_With_Delta()
    {
        var steps = Aggregate(new RawEvent(RawEventType.Wheel, 50, 50, 120, 0));
        var s = Assert.Single(steps);
        Assert.Equal(ActionType.Scroll, s.Type);
        Assert.Equal(120, s.ScrollDelta);
    }

    [Fact]
    public void Right_And_Middle_Clicks_Are_Classified()
    {
        var right = Aggregate(
            new RawEvent(RawEventType.RightDown, 1, 1, 0, 0),
            new RawEvent(RawEventType.RightUp, 1, 1, 0, 5));
        Assert.Equal(ActionType.RightClick, Assert.Single(right).Type);

        var middle = Aggregate(
            new RawEvent(RawEventType.MiddleDown, 1, 1, 0, 0),
            new RawEvent(RawEventType.MiddleUp, 1, 1, 0, 5));
        Assert.Equal(ActionType.MiddleClick, Assert.Single(middle).Type);
    }

    [Fact]
    public void Moves_Within_Threshold_Are_Compressed()
    {
        // First move emits; subsequent tiny, fast moves are skipped; a far move emits.
        var steps = Aggregate(
            new RawEvent(RawEventType.MouseMove, 0, 0, 0, 0),
            new RawEvent(RawEventType.MouseMove, 1, 1, 0, 10),   // dist ~1 < 5, time 10 < 50 -> skip
            new RawEvent(RawEventType.MouseMove, 2, 2, 0, 20),   // dist ~2 < 5, time 20 < 50 -> skip
            new RawEvent(RawEventType.MouseMove, 100, 100, 0, 200)); // dist large -> emit
        Assert.Equal(2, steps.Count);
        Assert.All(steps, s => Assert.Equal(ActionType.MouseMove, s.Type));
        Assert.Equal(0, steps[0].X);
        Assert.Equal(100, steps[1].X);
        Assert.Equal(200, steps[1].DelayBeforeMs); // 200 - 0
    }

    [Fact]
    public void Move_Emits_On_Time_Threshold_Even_If_Close()
    {
        var steps = Aggregate(
            new RawEvent(RawEventType.MouseMove, 0, 0, 0, 0),
            new RawEvent(RawEventType.MouseMove, 1, 1, 0, 60)); // dist small but time 60 >= 50 -> emit
        Assert.Equal(2, steps.Count);
    }

    [Fact]
    public void Up_Without_Down_Is_Ignored()
    {
        var steps = Aggregate(new RawEvent(RawEventType.LeftUp, 10, 10, 0, 0));
        Assert.Empty(steps);
    }

    [Fact]
    public void Empty_Input_Produces_Empty_Output()
    {
        Assert.Empty(Aggregate());
    }
}
