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
        // band = clamp(300*0.08, 3, 30) = 24 → |Y| <= 12 for every point. Low-pass + sin(πt) taper keeps
        // the smoothed wobble bounded by band/2 = 12 and pulled to 0 at both ends.
        var path = HumanMousePath.Generate(new IntPoint(0, 0), new IntPoint(300, 0), new Random(3));
        foreach (var p in path)
            Assert.InRange(Math.Abs(p.Y), 0, 12);
    }

    /// <summary>"夸张/锯齿"回归保护：平滑低通模型下相邻点横向(y)跳变远小于 band/2；
    /// 旧版逐点独立白噪声会让相邻点跳满整个 band(≈30) → 锯齿。这里用长直线放大效果。</summary>
    [Fact]
    public void Smoothed_Wobble_Steps_Are_Gentle_Not_Zigzag()
    {
        // (0,0)->(2000,0): band = clamp(2000*0.08, 3, 30) = 30 → maxOffset = 15. 低通保证 |Δlat| < 15
        // 对任意种子成立（Δoffset ≤ 0.3·2·maxOffset = 9，加 sin 变化项 < 1）。白噪声模型会逼近 30。
        var path = HumanMousePath.Generate(new IntPoint(0, 0), new IntPoint(2000, 0), new Random(5));
        double maxStep = 0;
        for (int i = 1; i < path.Count; i++)
            maxStep = Math.Max(maxStep, Math.Abs(path[i].Y - path[i - 1].Y));
        Assert.True(maxStep < 15, $"lateral step too jumpy for a smoothed path: {maxStep}");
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
        // 两端 sin(πt) 收口 + 低通从 0 起步，把首末几个内部点钉在轴线上（任何种子都同值），
        // 所以不能只比 a[1]；只要内部存在任意差异即可证明种子确实影响路径。
        bool anyDiffer = false;
        for (int i = 1; i < a.Count - 1; i++)
            if (a[i] != b[i]) { anyDiffer = true; break; }
        Assert.True(anyDiffer, "different seeds should yield different interior points");
    }

    [Fact]
    public void Same_Seed_Is_Reproducible()
    {
        var a = HumanMousePath.Generate(new IntPoint(0, 0), new IntPoint(300, 0), new Random(42));
        var b = HumanMousePath.Generate(new IntPoint(0, 0), new IntPoint(300, 0), new Random(42));
        Assert.Equal(a, b);
    }
}