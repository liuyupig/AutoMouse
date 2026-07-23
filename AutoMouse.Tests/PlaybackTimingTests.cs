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
}
