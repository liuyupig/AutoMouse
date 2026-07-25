using AutoMouse.Core;
using Xunit;

namespace AutoMouse.Tests;

public class PlaybackTimingTests
{
    private static ActionStep Step(int delay) =>
        new(ActionType.Wait, 0, 0, null, null, null, null, delay);

    [Fact]
    public void Speed_1_Preserves_Delay()
    {
        Assert.Equal(500, PlaybackTiming.ActualDelayMs(Step(500), 1.0));
    }

    [Fact]
    public void Speed_2_Halves_Delay()
    {
        Assert.Equal(250, PlaybackTiming.ActualDelayMs(Step(500), 2.0));
    }

    [Fact]
    public void Speed_0_5_Doubles_Delay()
    {
        Assert.Equal(1000, PlaybackTiming.ActualDelayMs(Step(500), 0.5));
    }

    [Fact]
    public void Negative_Delay_Becomes_Zero()
    {
        Assert.Equal(0, PlaybackTiming.ActualDelayMs(Step(-50), 1.0));
    }

    [Fact]
    public void NonPositive_Speed_Treated_As_1()
    {
        Assert.Equal(500, PlaybackTiming.ActualDelayMs(Step(500), 0.0));
        Assert.Equal(500, PlaybackTiming.ActualDelayMs(Step(500), -2.0));
    }

    [Fact]
    public void Distribute_Sums_To_Total_With_Correct_Length()
    {
        var d = PlaybackTiming.Distribute(400, 4);
        Assert.Equal(4, d.Length);
        Assert.Equal(400, d.Sum());
    }

    [Fact]
    public void Distribute_Eases_Ends_Larger_Than_Middle()
    {
        // Slow-fast-slow: end segments get more dwell than middle segments.
        var d = PlaybackTiming.Distribute(400, 4);
        Assert.True(d[0] > d[1]);
        Assert.True(d[3] > d[2]);
    }

    [Fact]
    public void Distribute_All_Segments_NonNegative()
    {
        var d = PlaybackTiming.Distribute(80, 8);
        Assert.All(d, x => Assert.True(x >= 0));
    }

    [Fact]
    public void Distribute_Handles_Single_Segment()
    {
        Assert.Equal(new[] { 123 }, PlaybackTiming.Distribute(123, 1));
        Assert.Empty(PlaybackTiming.Distribute(123, 0));
    }
}
