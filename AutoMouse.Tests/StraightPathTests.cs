using AutoMouse.Core;
using Xunit;

public class StraightPathTests
{
    [Fact]
    public void Near_Zero_Distance_Returns_Empty()
    {
        var p = new IntPoint(50, 50);
        Assert.Empty(StraightPath.Generate(p, new IntPoint(50, 50)));
    }

    [Fact]
    public void Endpoints_Are_Exact_First_And_Last()
    {
        var path = StraightPath.Generate(new IntPoint(0, 0), new IntPoint(300, 0));
        Assert.Equal(new IntPoint(0, 0), path[0]);
        Assert.Equal(new IntPoint(300, 0), path[^1]);
    }

    [Fact]
    public void All_Waypoints_Collinear_On_Horizontal_Line()
    {
        // Horizontal line (0,100)->(300,100): every waypoint must have Y == 100 (no lateral offset).
        var path = StraightPath.Generate(new IntPoint(0, 100), new IntPoint(300, 100));
        Assert.All(path, p => Assert.Equal(100, p.Y));
    }

    [Fact]
    public void Waypoint_Count_Scales_With_Distance()
    {
        // distance 400 → N = clamp(round(400/8),6,60) = 50 → length 52
        Assert.Equal(52, StraightPath.Generate(new IntPoint(0, 0), new IntPoint(400, 0)).Count);
        // very short → N clamps to 6 → length 8
        Assert.Equal(8, StraightPath.Generate(new IntPoint(0, 0), new IntPoint(10, 0)).Count);
    }

    [Fact]
    public void Axis_Progress_Is_Monotonic()
    {
        var path = StraightPath.Generate(new IntPoint(0, 0), new IntPoint(300, 0));
        for (int i = 1; i < path.Count; i++)
            Assert.True(path[i].X >= path[i - 1].X);
    }
}
