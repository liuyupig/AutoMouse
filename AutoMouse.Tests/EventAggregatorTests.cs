// AutoMouse.Tests/EventAggregatorTests.cs
using AutoMouse.Core;
using Xunit;

public class EventAggregatorTests
{
    private static IReadOnlyList<ActionStep> Aggregate(params RawEvent[] events) =>
        EventAggregator.Aggregate(events);

    private const int H = RecordingThresholds.DefaultTargetSize / 2; // 12

    [Fact]
    public void Single_Left_Click_Becomes_LeftClick_With_Default_Rect()
    {
        var steps = Aggregate(
            new RawEvent(RawEventType.LeftDown, 100, 100, 0, 0),
            new RawEvent(RawEventType.LeftUp, 100, 100, 0, 10));
        var s = Assert.Single(steps);
        Assert.Equal(ActionType.LeftClick, s.Type);
        Assert.Equal(100 - H, s.X);                       // rect top-left
        Assert.Equal(100 - H, s.Y);
        Assert.Equal(RecordingThresholds.DefaultTargetSize, s.Width);
        Assert.Equal(RecordingThresholds.DefaultTargetSize, s.Height);
        Assert.Equal(0, s.DelayBeforeMs);
    }

    [Fact]
    public void Left_Drag_Becomes_Drag_With_Start_And_End_Rects()
    {
        var steps = Aggregate(
            new RawEvent(RawEventType.LeftDown, 10, 10, 0, 0),
            new RawEvent(RawEventType.LeftUp, 200, 200, 0, 200));
        var s = Assert.Single(steps);
        Assert.Equal(ActionType.Drag, s.Type);
        Assert.Equal(10 - H, s.X);
        Assert.Equal(200 - H, s.DragEndX);
        Assert.Equal(RecordingThresholds.DefaultTargetSize, s.DragEndWidth);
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
        Assert.Equal(RecordingThresholds.DefaultTargetSize, s.Width);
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
        Assert.Equal(110, steps[1].DelayBeforeMs);
    }

    [Fact]
    public void Scroll_Event_Becomes_Scroll_Step_With_Delta_And_Rect()
    {
        var steps = Aggregate(new RawEvent(RawEventType.Wheel, 50, 50, 120, 0));
        var s = Assert.Single(steps);
        Assert.Equal(ActionType.Scroll, s.Type);
        Assert.Equal(120, s.ScrollDelta);
        Assert.Equal(RecordingThresholds.DefaultTargetSize, s.Width);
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
    public void MouseMove_Events_Are_Ignored()
    {
        var steps = Aggregate(
            new RawEvent(RawEventType.MouseMove, 0, 0, 0, 0),
            new RawEvent(RawEventType.MouseMove, 999, 999, 0, 50),
            new RawEvent(RawEventType.LeftDown, 10, 10, 0, 60),
            new RawEvent(RawEventType.LeftUp, 10, 10, 0, 70));
        Assert.Single(steps);
        Assert.Equal(ActionType.LeftClick, steps[0].Type);
    }

    [Fact]
    public void Two_Clicks_Apart_Beyond_Threshold_But_Within_Time_Do_Not_Merge()
    {
        var steps = Aggregate(
            new RawEvent(RawEventType.LeftDown, 10, 10, 0, 0),
            new RawEvent(RawEventType.LeftUp, 10, 10, 0, 10),
            new RawEvent(RawEventType.LeftDown, 25, 10, 0, 100),   // 15px > DoubleClickMovePx(5)
            new RawEvent(RawEventType.LeftUp, 25, 10, 0, 110));
        Assert.Equal(2, steps.Count);
        Assert.All(steps, s => Assert.Equal(ActionType.LeftClick, s.Type));
    }

    [Fact]
    public void Up_Without_Down_Is_Ignored() =>
        Assert.Empty(Aggregate(new RawEvent(RawEventType.LeftUp, 10, 10, 0, 0)));

    [Fact]
    public void Empty_Input_Produces_Empty_Output() => Assert.Empty(Aggregate());
}
