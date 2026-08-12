using AutoMouse.Core;
using Xunit;

namespace AutoMouse.Tests;

public class PlaybackPathTests
{
    private static readonly Random Rng = new(42);

    [Fact]
    public void Empty_Steps_Yield_Empty_Path()
    {
        Assert.Empty(PlaybackPath.Generate(Array.Empty<ActionStep>(), Rng));
    }

    [Fact]
    public void Single_Step_Yields_Its_Point()
    {
        var steps = new[] { new ActionStep(ActionType.LeftClick, 100, 200, MouseButton.Left, null, null, null, 0) };
        var path = PlaybackPath.Generate(steps, Rng);
        var p = Assert.Single(path);
        Assert.Equal(100, p.X);
        Assert.Equal(200, p.Y);
    }

    [Fact]
    public void Straight_Connects_Two_Points_Endpoint_To_Endpoint()
    {
        var steps = new[] {
            new ActionStep(ActionType.LeftClick, 0, 0, MouseButton.Left, null, null, null, 0, moveMode: MoveMode.Straight),
            new ActionStep(ActionType.LeftClick, 100, 0, MouseButton.Left, null, null, null, 0, moveMode: MoveMode.Straight),
        };
        var path = PlaybackPath.Generate(steps, Rng);
        Assert.Equal(0, path[0].X);       // starts at first anchor
        Assert.Equal(100, path[^1].X);    // ends at second anchor
        Assert.Equal(0, path[^1].Y);
    }

    [Fact]
    public void Wait_Step_Is_Skipped()
    {
        var steps = new[] {
            new ActionStep(ActionType.LeftClick, 10, 10, MouseButton.Left, null, null, null, 0, moveMode: MoveMode.Straight),
            new ActionStep(ActionType.Wait, 0, 0, null, null, null, null, 500),
            new ActionStep(ActionType.LeftClick, 20, 20, MouseButton.Left, null, null, null, 0, moveMode: MoveMode.Straight),
        };
        var path = PlaybackPath.Generate(steps, Rng);
        Assert.DoesNotContain(path, p => p.X == 0 && p.Y == 0);  // wait's (0,0) must not appear
        Assert.Equal(10, path[0].X);
        Assert.Equal(20, path[^1].X);
    }

    [Fact]
    public void Human_Path_Has_Intermediate_Waypoints()
    {
        var steps = new[] {
            new ActionStep(ActionType.LeftClick, 0, 0, MouseButton.Left, null, null, null, 0),
            new ActionStep(ActionType.LeftClick, 500, 500, MouseButton.Left, null, null, null, 0),
        };
        var path = PlaybackPath.Generate(steps, new Random(1));
        Assert.True(path.Count > 5);      // HumanMousePath produces 6..60 interior + 2 endpoints
        Assert.Equal(0, path[0].X);
        Assert.Equal(500, path[^1].X);
    }

    /// <summary>报告的 bug：有目标框(Width/Height)时预览轨迹只掉到框左上角 (X,Y)。修后应在框内分散落点。
    /// 预览/播放共用 ActionStep.LandingPoint，避免两套落点逻辑漂移。</summary>
    [Fact]
    public void Rect_Target_Lands_Inside_Rect_Not_Stuck_At_TopLeft()
    {
        var step = new ActionStep(ActionType.LeftClick, 100, 200, MouseButton.Left, null, null, null, 0,
                                  width: 50, height: 60);
        var seen = new HashSet<string>();
        var rng = new Random(123);
        for (int i = 0; i < 60; i++)
        {
            var p = Assert.Single(PlaybackPath.Generate(new[] { step }, rng));
            Assert.InRange(p.X, 100, 150); // 框 X 跨度 [100,150] 内
            Assert.InRange(p.Y, 200, 260); // 框 Y 跨度 [200,260] 内
            seen.Add(p.X + "," + p.Y);
        }
        // 框内随机 ⇒ 多个不同落点；恒为左上角 (100,200) 时 seen.Count==1，断言失败。
        Assert.True(seen.Count > 5, $"expected spread landings inside rect, got {seen.Count} distinct");
    }

    /// <summary>多步路径：末点应落在最后一个步的目标框内（而非其左上角）。</summary>
    [Fact]
    public void Rect_Target_MultiStep_Ends_Inside_Last_Rect()
    {
        var s1 = new ActionStep(ActionType.LeftClick, 100, 100, MouseButton.Left, null, null, null, 0, width: 40, height: 40);
        var s2 = new ActionStep(ActionType.LeftClick, 500, 500, MouseButton.Left, null, null, null, 0, width: 40, height: 40);
        var path = PlaybackPath.Generate(new[] { s1, s2 }, new Random(7));
        Assert.NotEmpty(path);
        Assert.InRange(path[^1].X, 500, 540); // s2 框内
        Assert.InRange(path[^1].Y, 500, 540);
    }
}
