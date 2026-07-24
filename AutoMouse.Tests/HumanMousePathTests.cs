using AutoMouse.Core;
using Xunit;

public class HumanMousePathTests
{
    [Fact]
    public void Near_Zero_Distance_Returns_Empty()
    {
        var p = new IntPoint(50, 50);
        Assert.Empty(HumanMousePath.Generate(p, new IntPoint(50, 50), new Random(1)));
        Assert.Empty(HumanMousePath.Generate(p, new IntPoint(50, 50), new Random(1)));
    }

    [Fact]
    public void Endpoints_Are_Exact_First_And_Last()
    {
        var from = new IntPoint(0, 0);
        var to = new IntPoint(300, 0);
        var path = HumanMousePath.Generate(from, to, new Random(7));
        Assert.Equal(from, path[0]);
        Assert.Equal(to, path[^1]);
    }

    [Fact]
    public void Interior_Lateral_Offset_Stays_Within_Band_Along_Strictly_Horizontal_Line()
    {
        // Horizontal line from (0,0)->(300,0): axis = X, lateral = Y.
        // band = clamp(300*0.12, 4, 60) = 36 → |Y| <= 18 for every interior point.
        var path = HumanMousePath.Generate(new IntPoint(0, 0), new IntPoint(300, 0), new Random(3));
        foreach (var p in path)
            Assert.InRange(Math.Abs(p.Y), 0, 18);
    }

    [Fact]
    public void Axis_Progress_Is_Monotonic_Non_Decreasing()
    {
        var path = HumanMousePath.Generate(new IntPoint(0, 0), new IntPoint(400, 0), new Random(9));
        for (int i = 1; i < path.Count; i++)
            Assert.True(path[i].X >= path[i - 1].X, $"X regressed at {i}: {path[i].X} < {path[i - 1].X}");
    }

    [Fact]
    public void Waypoint_Count_Scales_With_Distance_And_Is_Clamped()
    {
        // distance 400 → N = clamp(round(400/8),6,60) = 50 → path length = 52 (50 interior + 2 ends)
        Assert.Equal(52, HumanMousePath.Generate(new IntPoint(0, 0), new IntPoint(400, 0), new Random(1)).Count);
        // very short distance → N clamps to 6 → length 8
        Assert.Equal(8, HumanMousePath.Generate(new IntPoint(0, 0), new IntPoint(10, 0), new Random(1)).Count);
        // very long distance → N clamps to 60 → length 62
        Assert.Equal(62, HumanMousePath.Generate(new IntPoint(0, 0), new IntPoint(4000, 0), new Random(1)).Count);
    }

    [Fact]
    public void Different_Seed_Produces_Different_Interior_Points()
    {
        var a = HumanMousePath.Generate(new IntPoint(0, 0), new IntPoint(300, 0), new Random(1));
        var b = HumanMousePath.Generate(new IntPoint(0, 0), new IntPoint(300, 0), new Random(2));
        Assert.Equal(a[0], b[0]);
        Assert.Equal(a[^1], b[^1]);
        Assert.NotEqual(a[1], b[1]);
    }

    [Fact]
    public void Same_Seed_Is_Reproducible()
    {
        var a = HumanMousePath.Generate(new IntPoint(0, 0), new IntPoint(300, 0), new Random(42));
        var b = HumanMousePath.Generate(new IntPoint(0, 0), new IntPoint(300, 0), new Random(42));
        Assert.Equal(a, b);
    }
}