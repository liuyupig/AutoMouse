using AutoMouse.Core;
using Xunit;

public class MoveTimingTests
{
    [Fact]
    public void Clamps_To_Min_For_Tiny_Distance()
    {
        Assert.Equal(80, MoveTiming.DurationMs(0, 1.0));
        Assert.Equal(80, MoveTiming.DurationMs(5, 1.0));
    }

    [Fact]
    public void Clamps_To_Max_For_Huge_Distance()
    {
        Assert.Equal(600, MoveTiming.DurationMs(10000, 1.0));
    }

    [Fact]
    public void Scales_Linearly_In_Mid_Range()
    {
        // 200px × 1.2 = 240ms at 1.0×
        Assert.Equal(240, MoveTiming.DurationMs(200, 1.0));
    }

    [Fact]
    public void Divides_By_Speed_Multiplier()
    {
        Assert.Equal(120, MoveTiming.DurationMs(200, 2.0));
    }

    [Fact]
    public void NonPositive_Speed_Falls_Back_To_1x()
    {
        Assert.Equal(240, MoveTiming.DurationMs(200, 0));
        Assert.Equal(240, MoveTiming.DurationMs(200, -3));
    }
}
