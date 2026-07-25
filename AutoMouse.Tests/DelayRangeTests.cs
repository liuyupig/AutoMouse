using AutoMouse.Core;
using Xunit;

public class DelayRangeTests
{
    private static ActionStep Step(int min, int? max) =>
        new(ActionType.LeftClick, 0, 0, MouseButton.Left, null, null, null, min) { DelayMaxMs = max };

    [Fact]
    public void Null_Max_Returns_Min_Fixed()
    {
        var s = Step(150, null);
        Assert.Equal(150, PlaybackTiming.RandomDelayMs(s, new Random(1)));
    }

    [Fact]
    public void Equal_Min_Max_Returns_That_Value()
    {
        var s = Step(200, 200);
        Assert.Equal(200, PlaybackTiming.RandomDelayMs(s, new Random(1)));
    }

    [Fact]
    public void Random_Falls_Within_Inclusive_Range()
    {
        var s = Step(100, 300);
        var rng = new Random(7);
        for (int i = 0; i < 1000; i++)
        {
            int v = PlaybackTiming.RandomDelayMs(s, rng);
            Assert.InRange(v, 100, 300);
        }
    }

    [Fact]
    public void Max_Less_Than_Min_Clamps_To_Min()
    {
        var s = Step(250, 100);   // invalid range
        Assert.Equal(250, PlaybackTiming.RandomDelayMs(s, new Random(1)));
    }

    [Fact]
    public void Negative_Min_Clamped_To_Zero()
    {
        var s = Step(-50, null);
        Assert.Equal(0, PlaybackTiming.RandomDelayMs(s, new Random(1)));
    }
}
