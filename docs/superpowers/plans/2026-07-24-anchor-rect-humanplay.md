# AutoMouse 锚点化重构实现计划（矩形目标 + 人手播放）

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** 把 AutoMouse 从「录制整条轨迹→逐点瞬移回放」重构为「只记离散锚点（点击/滚轮/拖拽）→锚点即矩形目标（可拖拽编辑）→人手曲线（连线管道内随机撒点）+ 矩形内随机落点回放」，并在调整阶段用最顶层半透明 overlay 画连线、直接拖矩形。

**Architecture:** 纯逻辑层（Core）扩展：几何类型、`HumanMousePath`（连线即管道、长轴单调推进、侧向每点独立随机）、`MoveTiming`。`IActionExecutor` 降级为一组 dumb 原语（`MoveTo`/`SendDown`/`SendUp`/`SendWheel`/`GetCursorPosition`），路径编排与随机落点移交 `MacroPlayer`。`EventAggregator` 丢弃纯 `MouseMove`、给每个锚点附默认矩形（`DefaultTargetSize=24`，绕落点居中）。新增 `Overlay/OverlayWindow`（置顶透明、`WM_NCHITTEST` 区域穿透、拖主体移动/拖角点缩放、相邻矩形中心半透明连线）与纯函数 `OverlayHitTest`。`AppState` 增 `Editing`，录制停止后自动进入。

**Tech Stack:** C# / .NET 10 (`net10.0-windows`)，WPF，CommunityToolkit.Mvvm，xUnit，System.Text.Json。

**Spec:** `docs/superpowers/specs/2026-07-24-anchor-rect-humanplay-design.md`

## Global Constraints

- **Target framework:** `net10.0-windows`（已是），`WinExe`，`<UseWPF>true</UseWPF>`，Nullable + ImplicitUsings 已开。
- **录制范围：** 仅点击(左/右/中/双击)、滚轮、拖拽；**纯 `MouseMove` 不再记录**（`InputRecorder` 不入队，`EventAggregator` 不处理）。
- **默认矩形：** `RecordingThresholds.DefaultTargetSize = 24`，绕落点居中（`X = point − 12`，`X,Y` 为矩形**左上角**）。
- **落点：** 播放时在目标矩形内 `Random` 均匀随机取点；每次循环重新随机；`W/H` 为 0 或 null 即精确点。
- **人手路径：** 连线即管道，宽度 `band=clamp(distance×0.12,4,60)`；内部航点数 `N=clamp(round(distance/8),6,60)`；长轴单调推进 `t=i/(N+1)`；侧向每点**独立均匀随机** `[-band/2,band/2]`；首尾精确（`to`=落点）。
- **Overlay：** 置顶透明整屏；`WM_NCHITTEST` 命中矩形主体/角点返回 `HTCLIENT`，否则 `HTTRANSPARENT`；拖主体改 `X/Y`，拖角点改 `Width/Height`；相邻矩形中心画半透明直线。
- **工作流：** 录制→停止→自动进 `Editing`(弹 overlay)→完成/保存退出→F10 播放；Editing 中 F10 先收 overlay 再播放。
- **向后兼容：** 旧脚本无矩形字段时按「单点」加载。
- **鼠标专用；默认热键 F9=录制、F10=播放、F12=紧急停止。**
- **TDD：每个绿测试周期一次提交。**
- **Git identity**（若未全局配置）：`-c user.name="AutoMouse" -c user.email="automouse@local"`。

---

## File Structure

```
AutoMouse/
├── Core/
│   ├── Geometry.cs            (Task 1: IntPoint, IntRect)
│   ├── ActionStep.cs          (Task 2: +Width/Height/DragEndWidth/DragEndHeight)
│   ├── RecordingThresholds.cs (Task 2: + DefaultTargetSize)
│   ├── HumanMousePath.cs      (Task 3)
│   ├── PlaybackTiming.cs      (Task 4: + Distribute)
│   ├── MoveTiming.cs          (Task 4)
│   ├── IActionExecutor.cs     (Task 5: 原语化)
│   ├── MacroPlayer.cs         (Task 5: 路径编排 + 随机落点)
│   ├── EventAggregator.cs     (Task 6: 丢弃 Move + 附默认矩形)
│   └── InputRecorder.cs       (Task 6: 不入队 Move)
├── Win32/
│   ├── MouseController.cs     (Task 5: MoveTo/SendDown/SendUp/SendWheel)
│   └── Win32ActionExecutor.cs (Task 5: 实现原语)
├── Persistence/
│   └── ScriptRepository.cs    (Task 7: 新字段随 JSON 自动序列化，无需改代码；仅测试)
├── Overlay/
│   ├── OverlayHitTest.cs      (Task 8: 纯函数命中判定)
│   └── OverlayWindow.xaml(.cs)(Task 9: WPF 置顶透明编辑层)
├── ViewModels/
│   ├── AppState.cs            (Task 10: + Editing)
│   └── MainViewModel.cs       (Task 10: Editing 状态/overlay 显隐/完成命令)
├── MainWindow.xaml            (Task 10: 工具栏「完成编辑」按钮)
└── AutoMouse.Tests/           (各任务对应测试)
```

---

## Task 1: 几何类型 `IntPoint` / `IntRect`

**Files:**
- Create: `Core/Geometry.cs`
- Test: `AutoMouse.Tests/GeometryTests.cs`

**Interfaces:**
- Produces: `readonly record struct IntPoint(int X, int Y)`；`readonly record struct IntRect(int X, int Y, int Width, int Height)` 含 `Right`、`Bottom`、`Center`、`Contains(IntPoint)`、`RandomPoint(Random)`。

- [ ] **Step 1: 写失败测试**

```csharp
// AutoMouse.Tests/GeometryTests.cs
using AutoMouse.Core;
using Xunit;

public class GeometryTests
{
    [Fact]
    public void Rect_Derives_Right_Bottom_Center()
    {
        var r = new IntRect(10, 20, 24, 40);
        Assert.Equal(34, r.Right);
        Assert.Equal(60, r.Bottom);
        Assert.Equal(new IntPoint(22, 40), r.Center);
    }

    [Fact]
    public void Contains_Is_Inclusive_On_All_Edges()
    {
        var r = new IntRect(0, 0, 10, 10);
        Assert.True(r.Contains(new IntPoint(0, 0)));
        Assert.True(r.Contains(new IntPoint(10, 10)));
        Assert.False(r.Contains(new IntPoint(11, 5)));
        Assert.False(r.Contains(new IntPoint(5, 11)));
    }

    [Fact]
    public void RandomPoint_Stays_Inside_Rect()
    {
        var r = new IntRect(100, 200, 30, 40);
        var rng = new Random(1);
        for (int i = 0; i < 1000; i++)
            Assert.True(r.Contains(r.RandomPoint(rng)));
    }

    [Fact]
    public void RandomPoint_Of_Zero_Size_Rect_Is_The_Origin_Point()
    {
        var r = new IntRect(7, 9, 0, 0);
        Assert.Equal(new IntPoint(7, 9), r.RandomPoint(new Random(1)));
    }
}
```

- [ ] **Step 2: 运行测试确认失败**

Run: `dotnet test AutoMouse.Tests --filter "FullyQualifiedName~GeometryTests"`
Expected: FAIL，编译错误 `IntPoint/IntRect 未定义`。

- [ ] **Step 3: 写最小实现**

```csharp
// Core/Geometry.cs
namespace AutoMouse.Core;

public readonly record struct IntPoint(int X, int Y);

public readonly record struct IntRect(int X, int Y, int Width, int Height)
{
    public int Right => X + Width;
    public int Bottom => Y + Height;
    public IntPoint Center => new(X + Width / 2, Y + Height / 2);

    public bool Contains(IntPoint p) =>
        p.X >= X && p.X <= Right && p.Y >= Y && p.Y <= Bottom;

    /// <summary>Uniformly random point within the rect (inclusive). Zero-size → origin point.</summary>
    public IntPoint RandomPoint(Random rng)
    {
        if (Width <= 0 || Height <= 0) return new IntPoint(X, Y);
        return new IntPoint(X + rng.Next(Width + 1), Y + rng.Next(Height + 1));
    }
}
```

- [ ] **Step 4: 运行测试确认通过**

Run: `dotnet test AutoMouse.Tests --filter "FullyQualifiedName~GeometryTests"`
Expected: PASS（4 个测试）。

- [ ] **Step 5: 提交**

```bash
git add Core/Geometry.cs AutoMouse.Tests/GeometryTests.cs
git commit -m "feat(core): IntPoint/IntRect geometry with random-point sampling"
```

---

## Task 2: `ActionStep` 矩形字段 + `DefaultTargetSize`

**Files:**
- Modify: `Core/ActionStep.cs`
- Modify: `Core/RecordingThresholds.cs`
- Test: `AutoMouse.Tests/CoreModelsTests.cs`（已存在，追加用例）

**Interfaces:**
- Consumes: 无。
- Produces: `ActionStep.Width/Height/DragEndWidth/DragEndHeight`（`int?`，默认 null）；`RecordingThresholds.DefaultTargetSize = 24`。构造函数扩展为 12 参数（后 4 个默认 null），旧 8 参数调用点不受影响。

- [ ] **Step 1: 追加失败测试**

在 `AutoMouse.Tests/CoreModelsTests.cs` 末尾追加（先 Read 该文件确认命名空间与现有结构）：

```csharp
[Fact]
public void Rect_Fields_Default_Null_And_Round_Trip_Through_Record_Equality()
{
    var a = new ActionStep(ActionType.LeftClick, 5, 6, MouseButton.Left, null, null, null, 0);
    Assert.Null(a.Width);
    Assert.Null(a.Height);
    Assert.Null(a.DragEndWidth);
    Assert.Null(a.DragEndHeight);

    var b = new ActionStep(ActionType.LeftClick, 5, 6, MouseButton.Left, null, null, null, 0,
                          width: 24, height: 24);
    var copy = b with { };
    Assert.Equal(b, copy);          // record value equality includes new fields
    Assert.NotEqual(a, b);          // null != 24
    Assert.Equal(24, b.Width);
}
```

- [ ] **Step 2: 运行测试确认失败**

Run: `dotnet test AutoMouse.Tests --filter "FullyQualifiedName~CoreModelsTests"`
Expected: FAIL，编译错误（无 `Width` 等属性 / 构造函数无 `width` 参数）。

- [ ] **Step 3: 扩展 `ActionStep`**

替换 `Core/ActionStep.cs` 中字段块与构造函数为（保留 `Detail` 与命名空间）：

```csharp
public sealed record ActionStep
{
    public ActionType Type { get; set; }
    public int X { get; set; }
    public int Y { get; set; }
    public MouseButton? Button { get; set; }
    public int? ScrollDelta { get; set; }
    public int? DragEndX { get; set; }
    public int? DragEndY { get; set; }
    public int DelayBeforeMs { get; set; }

    // Target rectangle (top-left = X,Y). Null/0 ⇒ exact point. New in anchor-rect refactor.
    public int? Width { get; set; }
    public int? Height { get; set; }
    public int? DragEndWidth { get; set; }   // drag end-rect size
    public int? DragEndHeight { get; set; }

    [JsonIgnore]
    public string Detail => Type switch
    {
        ActionType.Drag => $"拖拽 → ({DragEndX}, {DragEndY})",
        ActionType.Scroll => $"滚轮 Δ={ScrollDelta}",
        ActionType.MouseMove => "移动",
        ActionType.Wait => "等待",
        _ => Button?.ToString() ?? "",
    };

    public ActionStep() { }

    public ActionStep(ActionType type, int x, int y, MouseButton? button,
                      int? scrollDelta, int? dragEndX, int? dragEndY, int delayBeforeMs,
                      int? width = null, int? height = null,
                      int? dragEndWidth = null, int? dragEndHeight = null)
    {
        Type = type;
        X = x; Y = y;
        Button = button;
        ScrollDelta = scrollDelta;
        DragEndX = dragEndX; DragEndY = dragEndY;
        DelayBeforeMs = delayBeforeMs;
        Width = width; Height = height;
        DragEndWidth = dragEndWidth; DragEndHeight = dragEndHeight;
    }
}
```

- [ ] **Step 4: 加 `DefaultTargetSize` 常量**

在 `Core/RecordingThresholds.cs` 末尾（`}` 前）加：

```csharp
    public const int DefaultTargetSize = 24;
```

- [ ] **Step 5: 运行测试确认通过**

Run: `dotnet test AutoMouse.Tests --filter "FullyQualifiedName~CoreModelsTests"`
Expected: PASS。再跑全量确保未破坏其他：
Run: `dotnet test AutoMouse.Tests`
Expected: 全绿（新字段默认 null，既有用例 record 相等仍成立）。

- [ ] **Step 6: 提交**

```bash
git add Core/ActionStep.cs Core/RecordingThresholds.cs AutoMouse.Tests/CoreModelsTests.cs
git commit -m "feat(core): ActionStep rectangle fields + DefaultTargetSize"
```

---

## Task 3: 人手路径 `HumanMousePath`

**Files:**
- Create: `Core/HumanMousePath.cs`
- Test: `AutoMouse.Tests/HumanMousePathTests.cs`

**Interfaces:**
- Consumes: `IntPoint`（Task 1）。
- Produces: `static List<IntPoint> HumanMousePath.Generate(IntPoint from, IntPoint to, Random rng)`。

- [ ] **Step 1: 写失败测试**

```csharp
// AutoMouse.Tests/HumanMousePathTests.cs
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
```

- [ ] **Step 2: 运行测试确认失败**

Run: `dotnet test AutoMouse.Tests --filter "FullyQualifiedName~HumanMousePathTests"`
Expected: FAIL，`HumanMousePath` 未定义。

- [ ] **Step 3: 写最小实现**

```csharp
// Core/HumanMousePath.cs
namespace AutoMouse.Core;

/// <summary>
/// Generates a human-like cursor path between two points: the straight line is treated as a
/// "tube" (oriented rectangle) of width = band; interior waypoints advance monotonically along
/// the axis and take an independent uniform-random lateral offset within [-band/2, band/2].
/// Endpoints are exact. Pure function; inject Random for deterministic tests.
/// </summary>
public static class HumanMousePath
{
    public static List<IntPoint> Generate(IntPoint from, IntPoint to, Random rng)
    {
        double dx = to.X - from.X;
        double dy = to.Y - from.Y;
        double distance = Math.Sqrt(dx * dx + dy * dy);
        if (distance < 1)
            return new List<IntPoint>();

        int n = Math.Clamp((int)Math.Round(distance / 8.0), 6, 60);
        double band = Math.Clamp(distance * 0.12, 4.0, 60.0);

        double ux = dx / distance;      // unit axis vector
        double uy = dy / distance;
        double nx = -uy;                // perpendicular (normal) to axis
        double ny = ux;

        var pts = new List<IntPoint>(n + 2) { from };
        for (int i = 1; i <= n; i++)
        {
            double t = i / (double)(n + 1);
            double baseX = from.X + dx * t;
            double baseY = from.Y + dy * t;
            double offset = (rng.NextDouble() * 2.0 - 1.0) * (band / 2.0); // [-band/2, band/2]
            double px = baseX + nx * offset;
            double py = baseY + ny * offset;
            pts.Add(new IntPoint((int)Math.Round(px), (int)Math.Round(py)));
        }
        pts.Add(to);
        return pts;
    }
}
```

- [ ] **Step 4: 运行测试确认通过**

Run: `dotnet test AutoMouse.Tests --filter "FullyQualifiedName~HumanMousePathTests"`
Expected: PASS（7 个测试）。

- [ ] **Step 5: 提交**

```bash
git add Core/HumanMousePath.cs AutoMouse.Tests/HumanMousePathTests.cs
git commit -m "feat(core): HumanMousePath line-tube random waypoint generator"
```

---

## Task 4: 移动时长 `MoveTiming` + 缓动分配 `PlaybackTiming.Distribute`

**Files:**
- Create: `Core/MoveTiming.cs`
- Modify: `Core/PlaybackTiming.cs`
- Test: `AutoMouse.Tests/MoveTimingTests.cs`、`AutoMouse.Tests/PlaybackTimingTests.cs`（后者已存在，追加用例）

**Interfaces:**
- Produces: `static int MoveTiming.DurationMs(double distance, double speedMultiplier)`；`static int[] PlaybackTiming.Distribute(int totalMs, int segments)`。

- [ ] **Step 1: 写失败测试（MoveTiming）**

```csharp
// AutoMouse.Tests/MoveTimingTests.cs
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
```

- [ ] **Step 2: 写失败测试（Distribute，追加到 `PlaybackTimingTests.cs`）**

```csharp
[Fact]
public void Distribute_Sums_To_Total_With_Correct_Length()
{
    var d = PlaybackTiming.Distribute(400, 4);
    Assert.Equal(4, d.Length);
    Assert.Equal(400, d.Sum());
}

[Fact]
public void Distribute_Eases_Middle_Segments_Larger_Than_Ends()
{
    var d = PlaybackTiming.Distribute(400, 4);
    Assert.True(d[1] > d[0]);
    Assert.True(d[2] > d[3]);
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
```

- [ ] **Step 3: 运行测试确认失败**

Run: `dotnet test AutoMouse.Tests --filter "FullyQualifiedName~MoveTimingTests|FullyQualifiedName~PlaybackTimingTests"`
Expected: FAIL，`MoveTiming` 未定义 / `Distribute` 未定义。

- [ ] **Step 4: 写 `MoveTiming`**

```csharp
// Core/MoveTiming.cs
namespace AutoMouse.Core;

/// <summary>Human-like move duration: grows with distance, clamped to [80,600]ms, ÷ speed.</summary>
public static class MoveTiming
{
    public static int DurationMs(double distance, double speedMultiplier)
    {
        if (speedMultiplier <= 0) speedMultiplier = 1.0;
        double raw = Math.Clamp(distance * 1.2, 80.0, 600.0) / speedMultiplier;
        return (int)Math.Round(raw);
    }
}
```

- [ ] **Step 5: 在 `PlaybackTiming.cs` 加 `Distribute`**

在 `Core/PlaybackTiming.cs` 的 `PlaybackTiming` 类内（`ActualDelayMs` 之后）追加：

```csharp
    /// <summary>Splits totalMs across `segments` with an ease-in/out (cosine) profile.
    /// Returns ints summing exactly to totalMs (rounding error absorbed by the last segment).</summary>
    public static int[] Distribute(int totalMs, int segments)
    {
        if (segments <= 0) return Array.Empty<int>();
        if (segments == 1) return new[] { totalMs };

        var weights = new double[segments];
        double sum = 0;
        for (int i = 0; i < segments; i++)
        {
            double t = (i + 0.5) / segments;                 // 0..1
            double w = 0.5 - 0.5 * Math.Cos(Math.PI * t);     // ease-in/out, 0..1
            weights[i] = w;
            sum += w;
        }

        var delays = new int[segments];
        int allocated = 0;
        for (int i = 0; i < segments - 1; i++)
        {
            delays[i] = (int)Math.Round(totalMs * weights[i] / sum);
            allocated += delays[i];
        }
        delays[segments - 1] = totalMs - allocated;           // absorb rounding
        return delays;
    }
```

- [ ] **Step 6: 运行测试确认通过**

Run: `dotnet test AutoMouse.Tests --filter "FullyQualifiedName~MoveTimingTests|FullyQualifiedName~PlaybackTimingTests"`
Expected: PASS。

- [ ] **Step 7: 提交**

```bash
git add Core/MoveTiming.cs Core/PlaybackTiming.cs AutoMouse.Tests/MoveTimingTests.cs AutoMouse.Tests/PlaybackTimingTests.cs
git commit -m "feat(core): MoveTiming duration + ease-in/out Distribute"
```

---

## Task 5: 执行器原语化 + `MacroPlayer` 人手路径/随机落点重写

> 这是最大的任务：`IActionExecutor` 从 `Execute(ActionStep)` 降级为一组 dumb 原语；`MacroPlayer` 接管路径编排与矩形内随机落点；`Win32ActionExecutor`/`MouseController` 实现原语；测试侧 `FakeExecutor` 与 `MacroPlayerTests` 重写。一个 reviewer gate，内含多个 TDD 小循环。

**Files:**
- Modify: `Core/IActionExecutor.cs`
- Modify: `Core/MacroPlayer.cs`
- Modify: `Win32/MouseController.cs`
- Modify: `Win32/Win32ActionExecutor.cs`
- Test: `AutoMouse.Tests/MacroPlayerTests.cs`（重写）

**Interfaces:**
- Consumes: `IntRect`（T1）、`HumanMousePath`（T3）、`MoveTiming`/`PlaybackTiming.Distribute`（T4）、`ActionStep` 矩形字段（T2）。
- Produces（供后续 Task 9/10 使用）：新 `IActionExecutor` 原语签名；`MacroPlayer(IActionExecutor, Random?)` 构造。

- [ ] **Step 1: 重写测试文件 `MacroPlayerTests.cs`（含新 `FakeExecutor`）**

整文件替换为：

```csharp
// AutoMouse.Tests/MacroPlayerTests.cs
using AutoMouse.Core;
using Xunit;

namespace AutoMouse.Tests;

internal sealed class FakeExecutor : IActionExecutor
{
    public abstract record Call
    {
        public sealed record Query : Call;
        public sealed record Move(int X, int Y) : Call;
        public sealed record Down(MouseButton Button) : Call;
        public sealed record Up(MouseButton Button) : Call;
        public sealed record Wheel(int Delta) : Call;
    }

    public List<Call> Calls { get; } = new();
    public IntPoint Pos { get; set; } = new(0, 0);

    public IntPoint GetCursorPosition() { Calls.Add(new Call.Query()); return Pos; }
    public void MoveTo(int x, int y) { Calls.Add(new Call.Move(x, y)); Pos = new IntPoint(x, y); }
    public void SendButtonDown(MouseButton b) => Calls.Add(new Call.Down(b));
    public void SendButtonUp(MouseButton b) => Calls.Add(new Call.Up(b));
    public void SendWheel(int delta) => Calls.Add(new Call.Wheel(delta));
}

public class MacroPlayerTests
{
    // Point click at (x,x) — null rect ⇒ exact landing.
    private static ActionStep Click(int x, int delay = 0) =>
        new(ActionType.LeftClick, x, x, MouseButton.Left, null, null, null, delay);

    // Rectangular click target: top-left (x,y), size s×s.
    private static ActionStep RectClick(int x, int y, int s, int delay = 0) =>
        new(ActionType.LeftClick, x, y, MouseButton.Left, null, null, null, delay, width: s, height: s);

    private static ActionStep Drag(int x1, int y1, int x2, int y2) =>
        new(ActionType.Drag, x1, y1, MouseButton.Left, null, x2, y2, 0,
            width: 20, height: 20, dragEndWidth: 20, dragEndHeight: 20);

    private static MacroScript Script(int loop, params ActionStep[] steps) =>
        new() { LoopCount = loop, SpeedMultiplier = 1.0, Steps = steps.ToList() };

    private static List<FakeExecutor.Call.Move> Moves(FakeExecutor e) =>
        e.Calls.OfType<FakeExecutor.Call.Move>().ToList();

    [Fact]
    public async Task Click_Lands_At_Exact_Point_When_No_Rect()
    {
        var e = new FakeExecutor();
        await new MacroPlayer(e, new Random(1)).PlayAsync(Script(1, Click(50)), CancellationToken.None);
        Assert.Contains(new FakeExecutor.Call.Move(50, 50), e.Calls);
        // exactly one down/up pair
        Assert.Single(e.Calls.OfType<FakeExecutor.Call.Down>());
        Assert.Single(e.Calls.OfType<FakeExecutor.Call.Up>());
    }

    [Fact]
    public async Task Click_Landing_Falls_Inside_The_Target_Rect()
    {
        var e = new FakeExecutor();
        // rect top-left (100,100), size 30×30 → landing must be in [100,130]×[100,130]
        await new MacroPlayer(e, new Random(1)).PlayAsync(Script(1, RectClick(100, 100, 30)), CancellationToken.None);
        var lastMove = Moves(e)[^1];
        Assert.InRange(lastMove.X, 100, 130);
        Assert.InRange(lastMove.Y, 100, 130);
    }

    [Fact]
    public async Task Landing_Differs_Across_Loops_For_Same_Rect_Step()
    {
        var e = new FakeExecutor();
        await new MacroPlayer(e, new Random(1)).PlayAsync(Script(3, RectClick(100, 100, 40)), CancellationToken.None);
        // Three loops → three landings (last Move before each Down). At least two should differ.
        var downs = e.Calls.OfType<FakeExecutor.Call.Down>().ToList();
        Assert.Equal(3, downs.Count);
        var landings = new List<IntPoint>();
        for (int i = 1; i < e.Calls.Count; i++)
            if (e.Calls[i] is FakeExecutor.Call.Down && e.Calls[i - 1] is FakeExecutor.Call.Move m)
                landings.Add(new IntPoint(m.X, m.Y));
        Assert.True(landings.Distinct().Count() >= 2);
    }

    [Fact]
    public async Task Cancellation_Mid_Playback_Throws_OperationCanceled()
    {
        var e = new FakeExecutor();
        var player = new MacroPlayer(e, new Random(1));
        var cts = new CancellationTokenSource();
        // delay keeps each loop bounded; cancel shortly after start.
        var play = player.PlayAsync(Script(0, RectClick(100, 100, 40, delay: 5)), cts.Token); // 0 = infinite
        await Task.Delay(150);
        cts.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => play);
        Assert.NotEmpty(e.Calls); // at least one move happened
    }

    [Fact]
    public async Task Drag_Moves_To_Start_Down_Walks_To_End_Up()
    {
        var e = new FakeExecutor();
        await new MacroPlayer(e, new Random(1)).PlayAsync(Script(1, Drag(10, 10, 300, 300)), CancellationToken.None);

        var down = Assert.Single(e.Calls.OfType<FakeExecutor.Call.Down>());
        Assert.Equal(MouseButton.Left, down.Button);
        var up = Assert.Single(e.Calls.OfType<FakeExecutor.Call.Up>());

        // Down must happen at a point inside the START rect (10..30), Up inside the END rect (300..320).
        int downIdx = e.Calls.IndexOf(down);
        int upIdx = e.Calls.IndexOf(up);
        var downAt = (FakeExecutor.Call.Move)e.Calls[downIdx - 1];
        var upAt = (FakeExecutor.Call.Move)e.Calls[upIdx - 1];
        Assert.InRange(downAt.X, 10, 30);
        Assert.InRange(upAt.X, 300, 320);
        Assert.True(upIdx > downIdx);
    }

    [Fact]
    public async Task DoubleClick_Produces_Two_Down_Up_Pairs()
    {
        var step = new ActionStep(ActionType.DoubleClick, 10, 10, MouseButton.Left, null, null, null, 0);
        var e = new FakeExecutor();
        await new MacroPlayer(e, new Random(1)).PlayAsync(Script(1, step), CancellationToken.None);
        Assert.Equal(2, e.Calls.OfType<FakeExecutor.Call.Down>().Count());
        Assert.Equal(2, e.Calls.OfType<FakeExecutor.Call.Up>().Count());
    }

    [Fact]
    public async Task Legacy_MouseMove_Only_Moves_No_Click()
    {
        var step = new ActionStep(ActionType.MouseMove, 100, 100, null, null, null, null, 0);
        var e = new FakeExecutor();
        await new MacroPlayer(e, new Random(1)).PlayAsync(Script(1, step), CancellationToken.None);
        Assert.NotEmpty(Moves(e));
        Assert.Empty(e.Calls.OfType<FakeExecutor.Call.Down>());
        Assert.Empty(e.Calls.OfType<FakeExecutor.Call.Up>());
    }

    [Fact]
    public async Task Scroll_MoveTo_Then_Wheel_At_Landing()
    {
        var step = new ActionStep(ActionType.Scroll, 50, 60, null, 120, null, null, 0, width: 10, height: 10);
        var e = new FakeExecutor();
        await new MacroPlayer(e, new Random(1)).PlayAsync(Script(1, step), CancellationToken.None);
        var w = Assert.Single(e.Calls.OfType<FakeExecutor.Call.Wheel>());
        Assert.Equal(120, w.Delta);
        var idx = e.Calls.IndexOf(w);
        var at = (FakeExecutor.Call.Move)e.Calls[idx - 1];
        Assert.InRange(at.X, 50, 60);
    }

    [Fact]
    public async Task Pre_Cancelled_Token_Throws_And_Executes_Nothing()
    {
        var e = new FakeExecutor();
        var cts = new CancellationTokenSource(); cts.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => new MacroPlayer(e, new Random(1)).PlayAsync(Script(1, Click(50)), cts.Token));
        Assert.Empty(e.Calls.OfType<FakeExecutor.Call.Down>());
    }

    private sealed class InlineProgress<T> : IProgress<T>
    {
        private readonly Action<T> _a;
        public InlineProgress(Action<T> a) => _a = a;
        public void Report(T v) => _a(v);
    }

    [Fact]
    public async Task Reports_Progress_For_Each_Step()
    {
        var e = new FakeExecutor();
        var reports = new List<PlaybackProgress>();
        IProgress<PlaybackProgress> p = new InlineProgress<PlaybackProgress>(reports.Add);
        await new MacroPlayer(e, new Random(1)).PlayAsync(Script(1, Click(1), Click(2)), CancellationToken.None, p);
        Assert.Equal(2, reports.Count);
        Assert.Equal(0, reports[0].StepIndex);
    }
}
```

> 注：`Landing_Differs_Across_Loops` 中收集 landing 的表达式较冗长；若更易读，可改写为遍历 `e.Calls`、每当遇到 `Down` 取前一个 `Move`。语义不变。

- [ ] **Step 2: 运行测试确认失败（编译错误）**

Run: `dotnet build AutoMouse.Tests`
Expected: 编译失败 —— `IActionExecutor` 无 `GetCursorPosition/MoveTo/...`，`FakeExecutor` 未实现新成员，`MacroPlayer` 仍是旧实现。

- [ ] **Step 3: 重写 `IActionExecutor.cs`**

```csharp
// Core/IActionExecutor.cs
namespace AutoMouse.Core;

/// <summary>Dumb primitive executor. The player composes paths & actions from these so it stays unit-testable.</summary>
public interface IActionExecutor
{
    IntPoint GetCursorPosition();
    void MoveTo(int x, int y);             // one SetCursorPos waypoint (assumes caller plans the path)
    void SendButtonDown(MouseButton button); // SendInput down at current cursor pos
    void SendButtonUp(MouseButton button);   // SendInput up
    void SendWheel(int delta);               // SendInput wheel at current cursor pos
}

public sealed record PlaybackProgress(int StepIndex, int TotalSteps, int LoopIndex);
```

- [ ] **Step 4: 重写 `MouseController.cs`**

```csharp
// Win32/MouseController.cs
using System.Runtime.InteropServices;
using AutoMouse.Core;

namespace AutoMouse.Win32;

/// <summary>Concrete mouse primitives via SetCursorPos + SendInput.</summary>
internal static class MouseController
{
    public static void MoveTo(int x, int y)
    {
        if (!NativeMethods.SetCursorPos(x, y))
            System.Diagnostics.Trace.WriteLine($"AutoMouse: SetCursorPos({x},{y}) failed; last error {Marshal.GetLastWin32Error()}");
    }

    public static void SendDown(MouseButton b) => Send(DownFlag(b));
    public static void SendUp(MouseButton b) => Send(UpFlag(b));
    public static void SendWheel(int delta) => Send(Win32Constants.MOUSEEVENTF_WHEEL, (uint)delta);

    private static uint DownFlag(MouseButton b) => b switch
    {
        MouseButton.Left => Win32Constants.MOUSEEVENTF_LEFTDOWN,
        MouseButton.Right => Win32Constants.MOUSEEVENTF_RIGHTDOWN,
        _ => Win32Constants.MOUSEEVENTF_MIDDLEDOWN,
    };
    private static uint UpFlag(MouseButton b) => b switch
    {
        MouseButton.Left => Win32Constants.MOUSEEVENTF_LEFTUP,
        MouseButton.Right => Win32Constants.MOUSEEVENTF_RIGHTUP,
        _ => Win32Constants.MOUSEEVENTF_MIDDLEUP,
    };

    private static void Send(uint flags, uint mouseData = 0)
    {
        var input = new INPUT
        {
            type = Win32Constants.INPUT_MOUSE,
            u = new INPUTUNION
            {
                mi = new MOUSEINPUT
                {
                    dx = 0, dy = 0, mouseData = mouseData, dwFlags = flags,
                    time = 0, dwExtraInfo = IntPtr.Zero,
                }
            }
        };
        uint sent = NativeMethods.SendInput(1, new[] { input }, Marshal.SizeOf<INPUT>());
        if (sent == 0)
            System.Diagnostics.Trace.WriteLine($"AutoMouse: SendInput returned 0 (flags=0x{flags:X}); last error {Marshal.GetLastWin32Error()}");
    }
}
```

- [ ] **Step 5: 重写 `Win32ActionExecutor.cs`**

```csharp
// Win32/Win32ActionExecutor.cs
using AutoMouse.Core;

namespace AutoMouse.Win32;

internal sealed class Win32ActionExecutor : IActionExecutor
{
    public IntPoint GetCursorPosition()
    {
        NativeMethods.GetCursorPos(out var p);
        return new IntPoint(p.X, p.Y);
    }
    public void MoveTo(int x, int y) => MouseController.MoveTo(x, y);
    public void SendButtonDown(MouseButton b) => MouseController.SendDown(b);
    public void SendButtonUp(MouseButton b) => MouseController.SendUp(b);
    public void SendWheel(int delta) => MouseController.SendWheel(delta);
}
```

- [ ] **Step 6: 重写 `MacroPlayer.cs`**

```csharp
// Core/MacroPlayer.cs
namespace AutoMouse.Core;

public sealed class MacroPlayer
{
    private readonly IActionExecutor _executor;
    private readonly Random _rng;
    private IntPoint _lastPoint;
    private double _speedMultiplier = 1.0;

    public MacroPlayer(IActionExecutor executor, Random? random = null)
    {
        _executor = executor;
        _rng = random ?? new Random();
    }
    public MacroPlayer() : this(new Win32.Win32ActionExecutor()) { }

    public async Task PlayAsync(MacroScript script, CancellationToken ct, IProgress<PlaybackProgress>? progress = null)
    {
        int totalLoops = script.LoopCount <= 0 ? int.MaxValue : script.LoopCount;
        int n = script.Steps.Count;
        _speedMultiplier = script.SpeedMultiplier > 0 ? script.SpeedMultiplier : 1.0;
        _lastPoint = _executor.GetCursorPosition();

        for (int loop = 0; loop < totalLoops; loop++)
        {
            for (int i = 0; i < n; i++)
            {
                ct.ThrowIfCancellationRequested();
                var step = script.Steps[i];
                progress?.Report(new PlaybackProgress(i, n, loop));

                int wait = PlaybackTiming.ActualDelayMs(step, _speedMultiplier);
                if (wait > 0) await Task.Delay(wait, ct).ConfigureAwait(false);

                ct.ThrowIfCancellationRequested();
                await PlayStepAsync(step, ct).ConfigureAwait(false);
            }
        }
    }

    private async Task PlayStepAsync(ActionStep step, CancellationToken ct)
    {
        switch (step.Type)
        {
            case ActionType.LeftClick:
                await MoveToLandingAsync(step, ct);
                _executor.SendButtonDown(MouseButton.Left);
                _executor.SendButtonUp(MouseButton.Left);
                break;
            case ActionType.RightClick:
                await MoveToLandingAsync(step, ct);
                _executor.SendButtonDown(MouseButton.Right);
                _executor.SendButtonUp(MouseButton.Right);
                break;
            case ActionType.MiddleClick:
                await MoveToLandingAsync(step, ct);
                _executor.SendButtonDown(MouseButton.Middle);
                _executor.SendButtonUp(MouseButton.Middle);
                break;
            case ActionType.DoubleClick:
                await MoveToLandingAsync(step, ct);
                _executor.SendButtonDown(MouseButton.Left);
                _executor.SendButtonUp(MouseButton.Left);
                _executor.SendButtonDown(MouseButton.Left);
                _executor.SendButtonUp(MouseButton.Left);
                break;
            case ActionType.Scroll:
                await MoveToLandingAsync(step, ct);
                _executor.SendWheel(step.ScrollDelta ?? 0);
                break;
            case ActionType.Drag:
                await PlayDragAsync(step, ct);
                break;
            case ActionType.MouseMove:
                await MoveToLandingAsync(step, ct);
                break;
            case ActionType.Wait:
                break; // delay already awaited
        }
    }

    private async Task PlayDragAsync(ActionStep step, CancellationToken ct)
    {
        var start = SampleLanding(step.X, step.Y, step.Width, step.Height);
        var end = SampleLanding(step.DragEndX ?? step.X, step.DragEndY ?? step.Y,
                                 step.DragEndWidth, step.DragEndHeight);
        await WalkPathAsync(start, ct);
        _executor.SendButtonDown(MouseButton.Left);
        await WalkPathAsync(end, ct);
        _executor.SendButtonUp(MouseButton.Left);
        _lastPoint = end;
    }

    private async Task MoveToLandingAsync(ActionStep step, CancellationToken ct)
    {
        var landing = SampleLanding(step.X, step.Y, step.Width, step.Height);
        await WalkPathAsync(landing, ct);
        _lastPoint = landing;
    }

    private async Task WalkPathAsync(IntPoint to, CancellationToken ct)
    {
        var path = HumanMousePath.Generate(_lastPoint, to, _rng);
        if (path.Count <= 1) { _executor.MoveTo(to.X, to.Y); _lastPoint = to; return; }

        int totalMs = MoveTiming.DurationMs(Distance(_lastPoint, to), _speedMultiplier);
        int[] delays = PlaybackTiming.Distribute(totalMs, path.Count - 1);
        for (int i = 1; i < path.Count; i++)
        {
            ct.ThrowIfCancellationRequested();
            _executor.MoveTo(path[i].X, path[i].Y);
            _lastPoint = path[i];
            if (delays[i - 1] > 0) await Task.Delay(delays[i - 1], ct).ConfigureAwait(false);
        }
        _executor.MoveTo(to.X, to.Y); // guarantee exact endpoint
        _lastPoint = to;
    }

    private static IntPoint SampleLanding(int x, int y, int? w, int? h)
    {
        int width = w ?? 0, height = h ?? 0;
        if (width <= 0 || height <= 0) return new IntPoint(x, y);
        return new IntRect(x, y, width, height).RandomPoint(Random.Shared);
    }

    private static double Distance(IntPoint a, IntPoint b)
    {
        double dx = a.X - b.X, dy = a.Y - b.Y;
        return Math.Sqrt(dx * dx + dy * dy);
    }
}
```

> 注：`SampleLanding` 用 `Random.Shared`（运行期），测试通过矩形范围断言而非精确值，故确定性不受影响。若需可注入种子的落点，后续可加字段；当前 YAGNI。

- [ ] **Step 7: 运行测试确认通过**

Run: `dotnet test AutoMouse.Tests --filter "FullyQualifiedName~MacroPlayerTests"`
Expected: PASS（9 个测试；含真实 `Task.Delay`，单测约 1–2 秒可接受）。

- [ ] **Step 8: 全量回归**

Run: `dotnet test AutoMouse.Tests`
Expected: 全绿。`MouseControllerSmokeTests` 只用 `NativeMethods`，不受影响。

- [ ] **Step 9: 提交**

```bash
git add Core/IActionExecutor.cs Core/MacroPlayer.cs Win32/MouseController.cs Win32/Win32ActionExecutor.cs AutoMouse.Tests/MacroPlayerTests.cs
git commit -m "feat(core): primitive executor + human-path player with random rect landing"
```

---

## Task 6: 录制范围收紧（丢弃纯移动 + 附默认矩形）

**Files:**
- Modify: `Core/EventAggregator.cs`
- Modify: `Core/InputRecorder.cs`
- Test: `AutoMouse.Tests/EventAggregatorTests.cs`（重写：删 Move 用例、加矩形用例）

**Interfaces:**
- Consumes: `ActionStep` 矩形字段 + `RecordingThresholds.DefaultTargetSize`（T2）。
- Produces: 录制产物为带默认矩形的锚点（点击/滚轮/拖拽），无 `MouseMove`。

- [ ] **Step 1: 重写 `EventAggregatorTests.cs`**

整文件替换为（删除两个 `Move_*` 用例，新增矩形断言；其余用例把 `X` 断言改为「矩形左上角 = 落点 − 12」，并断言 `Width`）：

```csharp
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
    public void Up_Without_Down_Is_Ignored() =>
        Assert.Empty(Aggregate(new RawEvent(RawEventType.LeftUp, 10, 10, 0, 0)));

    [Fact]
    public void Empty_Input_Produces_Empty_Output() => Assert.Empty(Aggregate());
}
```

- [ ] **Step 2: 运行测试确认失败**

Run: `dotnet test AutoMouse.Tests --filter "FullyQualifiedName~EventAggregatorTests"`
Expected: FAIL（旧聚合器仍产出 Move、且无矩形）。

- [ ] **Step 3: 修改 `InputRecorder.cs` —— 不入队 Move**

在 `HookCallback` 中，仅当 `type.HasValue && type.Value != RawEventType.MouseMove` 才入队。替换入队那一行：

```csharp
            if (type.HasValue && type.Value != RawEventType.MouseMove)
                _events.Enqueue(new RawEvent(type.Value, info.pt.X, info.pt.Y, scroll, info.time));
```

- [ ] **Step 4: 修改 `EventAggregator.cs` —— 删 Move、附默认矩形**

将 `AggStep` record 增加矩形字段，删除 `case RawEventType.MouseMove` 分支，并在生成 click/scroll/drag 的 `new AggStep(...)` 处填入 `W=H=DefaultTargetSize`、坐标改为 `point − DefaultTargetSize/2`。完整替换 `EventAggregator.cs`：

```csharp
// Core/EventAggregator.cs
namespace AutoMouse.Core;

/// <summary>
/// Converts a raw hook-event stream into anchor steps (clicks / scroll / drag only).
/// Pure MouseMove is dropped. Each anchor gets a default rectangle centered on its point.
/// </summary>
public static class EventAggregator
{
    private const int H = RecordingThresholds.DefaultTargetSize / 2;
    private const int S = RecordingThresholds.DefaultTargetSize;

    private sealed record AggStep(
        ActionType Type, int X, int Y, MouseButton? Button,
        int? ScrollDelta, int? DragEndX, int? DragEndY,
        int? Width, int? Height, int? DragEndWidth, int? DragEndHeight,
        long AbsTimeMs);

    public static IReadOnlyList<ActionStep> Aggregate(IEnumerable<RawEvent> events)
    {
        var primitives = new List<AggStep>();
        var downs = new Dictionary<MouseButton, (int X, int Y, long T)>();

        foreach (var e in events)
        {
            switch (e.Type)
            {
                case RawEventType.LeftDown:   downs[MouseButton.Left] = (e.X, e.Y, e.TimestampMs); break;
                case RawEventType.RightDown:  downs[MouseButton.Right] = (e.X, e.Y, e.TimestampMs); break;
                case RawEventType.MiddleDown: downs[MouseButton.Middle] = (e.X, e.Y, e.TimestampMs); break;

                case RawEventType.LeftUp:   ResolveUp(MouseButton.Left, e, primitives, downs); break;
                case RawEventType.RightUp:  ResolveUp(MouseButton.Right, e, primitives, downs); break;
                case RawEventType.MiddleUp: ResolveUp(MouseButton.Middle, e, primitives, downs); break;

                case RawEventType.Wheel:
                    primitives.Add(new AggStep(ActionType.Scroll, e.X - H, e.Y - H, null, e.ScrollDelta,
                                               null, null, S, S, null, null, e.TimestampMs));
                    break;
                // RawEventType.MouseMove intentionally ignored.
            }
        }

        var merged = MergeDoubleClicks(primitives);
        return AssignDelays(merged);
    }

    private static void ResolveUp(MouseButton button, RawEvent e, List<AggStep> primitives,
        Dictionary<MouseButton, (int X, int Y, long T)> downs)
    {
        if (!downs.TryGetValue(button, out var down)) return;
        downs.Remove(button);

        int moved = Distance(down.X, down.Y, e.X, e.Y);
        long elapsed = e.TimestampMs - down.T;
        bool sameSpot = moved <= RecordingThresholds.ClickMovePx;
        bool quick = elapsed <= RecordingThresholds.ClickTimeMs;

        if (sameSpot && quick)
        {
            var type = button switch
            {
                MouseButton.Left => ActionType.LeftClick,
                MouseButton.Right => ActionType.RightClick,
                _ => ActionType.MiddleClick,
            };
            primitives.Add(new AggStep(type, e.X - H, e.Y - H, button, null, null, null, S, S, null, null, e.TimestampMs));
        }
        else if (button == MouseButton.Left && !sameSpot)
        {
            primitives.Add(new AggStep(ActionType.Drag, down.X - H, down.Y - H, MouseButton.Left,
                                       null, e.X - H, e.Y - H, S, S, S, S, e.TimestampMs));
        }
        else
        {
            var type = button == MouseButton.Right ? ActionType.RightClick : ActionType.MiddleClick;
            primitives.Add(new AggStep(type, e.X - H, e.Y - H, button, null, null, null, S, S, null, null, e.TimestampMs));
        }
    }

    private static List<AggStep> MergeDoubleClicks(List<AggStep> steps)
    {
        var result = new List<AggStep>();
        int i = 0;
        while (i < steps.Count)
        {
            var cur = steps[i];
            if (cur.Type == ActionType.LeftClick && i + 1 < steps.Count && steps[i + 1].Type == ActionType.LeftClick)
            {
                var next = steps[i + 1];
                bool closePos = Distance(cur.X, cur.Y, next.X, next.Y) <= RecordingThresholds.DoubleClickMovePx;
                bool closeTime = (next.AbsTimeMs - cur.AbsTimeMs) <= RecordingThresholds.DoubleClickTimeMs;
                if (closePos && closeTime)
                {
                    result.Add(cur with { Type = ActionType.DoubleClick });
                    i += 2;
                    continue;
                }
            }
            result.Add(cur);
            i++;
        }
        return result;
    }

    private static List<ActionStep> AssignDelays(List<AggStep> steps)
    {
        var result = new List<ActionStep>(steps.Count);
        long? prevTime = null;
        foreach (var s in steps)
        {
            int delay = prevTime is null ? 0 : (int)Math.Clamp(s.AbsTimeMs - prevTime.Value, 0, int.MaxValue);
            result.Add(new ActionStep(s.Type, s.X, s.Y, s.Button, s.ScrollDelta, s.DragEndX, s.DragEndY, delay,
                                      s.Width, s.Height, s.DragEndWidth, s.DragEndHeight));
            prevTime = s.AbsTimeMs;
        }
        return result;
    }

    private static int Distance(int x1, int y1, int x2, int y2)
    {
        int dx = x1 - x2, dy = y1 - y2;
        return (int)Math.Sqrt(dx * dx + dy * dy);
    }
}
```

> 说明：双击合并的「位置接近」阈值加了 `+ S`，因为两个矩形左上角之差比原落点之差最多多 `S`（同向偏移时为 0）。这保证原本判为双击的两点（落点差 ≤ 5）合并后仍被识别。

- [ ] **Step 5: 运行测试确认通过**

Run: `dotnet test AutoMouse.Tests --filter "FullyQualifiedName~EventAggregatorTests"`
Expected: PASS（9 个测试）。

- [ ] **Step 6: 全量回归**

Run: `dotnet test AutoMouse.Tests`
Expected: 全绿。

- [ ] **Step 7: 提交**

```bash
git add Core/EventAggregator.cs Core/InputRecorder.cs AutoMouse.Tests/EventAggregatorTests.cs
git commit -m "feat(core): drop pure moves from recording; attach default rect to anchors"
```

---

## Task 7: 脚本持久化新字段往返 + 向后兼容

**Files:**
- Modify: `AutoMouse.Tests/ScriptRepositoryTests.cs`（追加用例）
- 无需改 `Persistence/ScriptRepository.cs`（`System.Text.Json` 自动序列化新 public 属性；`WhenWritingNull` 已保证 null 字段不写出）。

**Interfaces:**
- Consumes: `ActionStep` 矩形字段（T2）。
- Produces: `.json` 含矩形字段；旧 `.json`（无字段）加载为单点（null）。

- [ ] **Step 1: 追加失败测试**

在 `ScriptRepositoryTests.cs` 追加：

```csharp
[Fact]
public void RoundTrip_Preserves_Rectangle_Fields()
{
    var script = new MacroScript();
    script.Steps.Add(new ActionStep(ActionType.LeftClick, 100, 200, MouseButton.Left, null, null, null, 0,
                                    width: 30, height: 40));
    script.Steps.Add(new ActionStep(ActionType.Drag, 1, 2, MouseButton.Left, null, 80, 90, 0,
                                    width: 10, height: 10, dragEndWidth: 20, dragEndHeight: 25));

    var rt = ScriptRepository.FromJson(ScriptRepository.ToJson(script));

    Assert.Equal(30, rt.Steps[0].Width);
    Assert.Equal(40, rt.Steps[0].Height);
    Assert.Equal(20, rt.Steps[1].DragEndWidth);
    Assert.Equal(25, rt.Steps[1].DragEndHeight);
}

[Fact]
public void Legacy_Json_Without_Rect_Fields_Loads_As_Null_Point_Targets()
{
    // Hand-written legacy script (no Width/Height) — must load without throwing, fields null.
    const string legacy = @"{
      ""Name"": ""old"",
      ""LoopCount"": 1,
      ""SpeedMultiplier"": 1.0,
      ""Steps"": [
        { ""Type"": ""LeftClick"", ""X"": 5, ""Y"": 6, ""Button"": ""Left"", ""DelayBeforeMs"": 0 }
      ]
    }";
    var script = ScriptRepository.FromJson(legacy);
    var s = Assert.Single(script.Steps);
    Assert.Null(s.Width);
    Assert.Null(s.Height);
    Assert.Equal(5, s.X);
}

[Fact]
public void Json_Omits_Null_Rect_Fields()
{
    var script = new MacroScript();
    script.Steps.Add(new ActionStep(ActionType.LeftClick, 1, 2, MouseButton.Left, null, null, null, 10));
    string json = ScriptRepository.ToJson(script);
    Assert.DoesNotContain("Width", json);
    Assert.DoesNotContain("DragEndWidth", json);
}
```

- [ ] **Step 2: 运行测试确认状态**

Run: `dotnet test AutoMouse.Tests --filter "FullyQualifiedName~ScriptRepositoryTests"`
Expected: 由于新字段已存在（T2）且 JSON 自动序列化，三个新用例**应直接通过**（此任务主要是锁定向后兼容契约）。若失败，检查 `ActionStep` 字段是否 public 可写。

- [ ] **Step 3: 提交**

```bash
git add AutoMouse.Tests/ScriptRepositoryTests.cs
git commit -m "test(persistence): rectangle field round-trip + legacy backward compat"
```

---

## Task 8: `OverlayHitTest` 纯函数命中判定

**Files:**
- Create: `Overlay/OverlayHitTest.cs`
- Test: `AutoMouse.Tests/OverlayHitTestTests.cs`

**Interfaces:**
- Consumes: `IntRect`、`IntPoint`（T1）。
- Produces: `enum HitRegion { None, Body, CornerTL, CornerTR, CornerBL, CornerBR }`；`static HitRegion OverlayHitTest.HitTest(IntRect rect, IntPoint p, int handleSize)`。

- [ ] **Step 1: 写失败测试**

```csharp
// AutoMouse.Tests/OverlayHitTestTests.cs
using AutoMouse.Core;
using AutoMouse.Overlay;
using Xunit;

public class OverlayHitTestTests
{
    private static readonly IntRect R = new(100, 100, 200, 150); // corners at (100,100),(300,100),(100,250),(300,250)
    private const int H = 10;

    [Fact]
    public void Point_Outside_Returns_None()
    {
        Assert.Equal(HitRegion.None, OverlayHitTest.HitTest(R, new IntPoint(50, 50), H));
        Assert.Equal(HitRegion.None, OverlayHitTest.HitTest(R, new IntPoint(400, 400), H));
    }

    [Fact]
    public void Interior_Point_Returns_Body()
    {
        Assert.Equal(HitRegion.Body, OverlayHitTest.HitTest(R, new IntPoint(200, 175), H));
    }

    [Theory]
    [InlineData(100, 100, HitRegion.CornerTL)]
    [InlineData(300, 100, HitRegion.CornerTR)]
    [InlineData(100, 250, HitRegion.CornerBL)]
    [InlineData(300, 250, HitRegion.CornerBR)]
    public void Corner_Points_Hit_Their_Handles(int x, int y, HitRegion expected)
    {
        Assert.Equal(expected, OverlayHitTest.HitTest(R, new IntPoint(x, y), H));
    }

    [Fact]
    public void Corner_Handles_Take_Precedence_Over_Body_At_Overlap()
    {
        // A point slightly inside the top-left corner but within the handle square should be a corner.
        Assert.Equal(HitRegion.CornerTL, OverlayHitTest.HitTest(R, new IntPoint(104, 104), H));
    }
}
```

- [ ] **Step 2: 运行测试确认失败**

Run: `dotnet test AutoMouse.Tests --filter "FullyQualifiedName~OverlayHitTestTests"`
Expected: FAIL，`OverlayHitTest`/`HitRegion` 未定义。

- [ ] **Step 3: 写实现**

```csharp
// Overlay/OverlayHitTest.cs
using AutoMouse.Core;

namespace AutoMouse.Overlay;

public enum HitRegion { None, Body, CornerTL, CornerTR, CornerBL, CornerBR }

/// <summary>Pure hit-testing for the overlay editor. Corners (handle-sized squares centered on
/// each rect corner) take precedence over the body. Shared by the managed mouse handler and the
/// WM_NCHITTEST hook so they agree on what is interactive.</summary>
public static class OverlayHitTest
{
    public static HitRegion HitTest(IntRect rect, IntPoint p, int handleSize)
    {
        int h = handleSize / 2;
        if (InSquare(p, rect.X, rect.Y, h)) return HitRegion.CornerTL;
        if (InSquare(p, rect.Right, rect.Y, h)) return HitRegion.CornerTR;
        if (InSquare(p, rect.X, rect.Bottom, h)) return HitRegion.CornerBL;
        if (InSquare(p, rect.Right, rect.Bottom, h)) return HitRegion.CornerBR;
        if (rect.Contains(p)) return HitRegion.Body;
        return HitRegion.None;
    }

    private static bool InSquare(IntPoint p, int cx, int cy, int h) =>
        Math.Abs(p.X - cx) <= h && Math.Abs(p.Y - cy) <= h;
}
```

- [ ] **Step 4: 运行测试确认通过**

Run: `dotnet test AutoMouse.Tests --filter "FullyQualifiedName~OverlayHitTestTests"`
Expected: PASS。

- [ ] **Step 5: 提交**

```bash
git add Overlay/OverlayHitTest.cs AutoMouse.Tests/OverlayHitTestTests.cs
git commit -m "feat(overlay): pure OverlayHitTest for rect body/corner hit detection"
```

---

## Task 9: `OverlayWindow` 置顶透明编辑层

> WPF 视图，难单测。本任务以「可编译 + 手动验证」收尾。`OverlayHitTest`（T8）保证命中逻辑已测。

**Files:**
- Create: `Overlay/OverlayWindow.xaml`
- Create: `Overlay/OverlayWindow.xaml.cs`
- Modify: `AutoMouse.csproj`（确保 `Overlay/*.xaml` 被编译——SDK 默认会，无需改；若 `Overlay` 子目录下 xaml 未被 `UseWPF` 自动纳入，确认 `DefaultItemExcludes` 不排除它）。

**Interfaces:**
- Consumes: `ActionStep`（含矩形字段）、`OverlayHitTest`/`HitRegion`（T8）。
- Produces: `OverlayWindow`（供 VM 持有），公开 `void Bind(ObservableCollection<ActionStep> steps, Action<ActionStep> stepMutated)`。

- [ ] **Step 1: 写 XAML**

```xml
<!-- Overlay/OverlayWindow.xaml -->
<Window x:Class="AutoMouse.Overlay.OverlayWindow"
        xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
        xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
        Title="AutoMouse Overlay" WindowStyle="None" ResizeMode="NoResize"
        AllowsTransparency="True" Background="Transparent"
        Topmost="True" ShowInTaskbar="False" WindowStartupLocation="Manual">
    <Canvas x:Name="Surface" Background="Transparent" />
</Window>
```

- [ ] **Step 2: 写 code-behind**

```csharp
// Overlay/OverlayWindow.xaml.cs
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shapes;
using AutoMouse.Core;

namespace AutoMouse.Overlay;

public partial class OverlayWindow : Window
{
    private const int HandleSize = 12;
    // Fill/stroke alpha: semi-transparent per spec.
    private static readonly Brush RectFill = new SolidColorBrush(Color.FromArgb(0x28, 0x00, 0xBF, 0xFF));
    private static readonly Brush RectStroke = new SolidColorBrush(Color.FromArgb(0xB0, 0x00, 0xBF, 0xFF));
    private static readonly Brush HandleFill = new SolidColorBrush(Color.FromArgb(0xC0, 0xFF, 0xD7, 0x00));
    private static readonly Brush LineStroke = new SolidColorBrush(Color.FromArgb(0x60, 0xFF, 0xD7, 0x00));

    private ObservableCollection<ActionStep>? _steps;
    private Action<int>? _stepMutated;  // index of the step that was edited
    private int _dragStepIndex = -1;
    private double _scaleX = 1.0, _scaleY = 1.0;   // DIP-per-physical-pixel

    public OverlayWindow()
    {
        InitializeComponent();
        Surface.MouseLeftButtonDown += OnMouseDown;
        Surface.MouseMove += OnMouseMove;
        Surface.MouseLeftButtonUp += OnMouseUp;
        Loaded += OnLoaded;
    }

    /// <summary>Bind the step list and a callback fired whenever a rect is edited so the DataGrid can nudge-refresh.</summary>
    public void Bind(ObservableCollection<ActionStep> steps, Action<int> stepMutated) // index of edited step
    {
        if (_steps is not null) _steps.CollectionChanged -= OnStepsChanged;
        _steps = steps;
        _stepMutated = stepMutated;
        _steps.CollectionChanged += OnStepsChanged;
        Redraw();
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        // Cover the virtual screen (all monitors).
        Left = SystemParameters.VirtualScreenLeft;
        Top = SystemParameters.VirtualScreenTop;
        Width = SystemParameters.VirtualScreenWidth;
        Height = SystemParameters.VirtualScreenHeight;

        // DPI: physical px (storage) → DIP (layout). Hook/SetCursorPos use physical px.
        var src = PresentationSource.FromVisual(this);
        _scaleX = src?.CompositionTarget?.TransformToDevice.M11 ?? 1.0;
        _scaleY = src?.CompositionTarget?.TransformToDevice.M22 ?? 1.0;

        // Click-through via WM_NCHITTEST.
        var helper = new WindowInteropHelper(this);
        var hwndSource = HwndSource.FromHwnd(helper.Handle);
        hwndSource?.AddHook(WndProc);

        Redraw();
    }

    // Physical px → DIP for drawing.
    private double DipX(int px) => px / _scaleX;
    private double DipY(int py) => py / _scaleY;
    // DIP → physical px for hit-testing (mouse coords come in DIP).
    private int PxX(double dip) => (int)Math.Round(dip * _scaleX);
    private int PxY(double dip) => (int)Math.Round(dip * _scaleY);

    private void OnStepsChanged(object? s, NotifyCollectionChangedEventArgs e) => Redraw();

    private void Redraw()
    {
        if (_steps is null || !IsLoaded) return;
        Surface.Children.Clear();
        if (_steps.Count == 0) return;

        var centers = new List<Point>();
        for (int i = 0; i < _steps.Count; i++)
        {
            var s = _steps[i];
            var rect = RectOf(s);
            // body
            var body = new Rectangle
            {
                Width = DipX(rect.Width), Height = DipY(rect.Height),
                Fill = RectFill, Stroke = RectStroke, StrokeThickness = 1.5,
                Tag = (s, HitRegion.Body),
            };
            Canvas.SetLeft(body, DipX(rect.X));
            Canvas.SetTop(body, DipY(rect.Y));
            Surface.Children.Add(body);
            // corner handles
            AddHandle(rect.X, rect.Y, (s, HitRegion.CornerTL));
            AddHandle(rect.Right, rect.Y, (s, HitRegion.CornerTR));
            AddHandle(rect.X, rect.Bottom, (s, HitRegion.CornerBL));
            AddHandle(rect.Right, rect.Bottom, (s, HitRegion.CornerBR));
            centers.Add(new Point(rect.Center.X, rect.Center.Y));
        }
        // connector lines between consecutive centers (shortest distance)
        for (int i = 1; i < centers.Count; i++)
        {
            var line = new Line
            {
                X1 = DipX((int)centers[i - 1].X), Y1 = DipY((int)centers[i - 1].Y),
                X2 = DipX((int)centers[i].X), Y2 = DipY((int)centers[i].Y),
                Stroke = LineStroke, StrokeThickness = 1.5,
            };
            Surface.Children.Insert(0, line); // lines under rects
        }
    }

    private void AddHandle(int px, int py, object tag)
    {
        double s = DipX(HandleSize);
        var h = new Rectangle
        {
            Width = s, Height = s, Fill = HandleFill, Stroke = RectStroke, StrokeThickness = 1, Tag = tag,
        };
        Canvas.SetLeft(h, DipX(px) - s / 2);
        Canvas.SetTop(h, DipY(py) - s / 2);
        Surface.Children.Add(h);
    }

    private static IntRect RectOf(ActionStep s)
    {
        int w = s.Width ?? 0, h = s.Height ?? 0;
        int ew = s.DragEndWidth ?? 0, eh = s.DragEndHeight ?? 0;
        // For drag we draw the start rect; the connector line (already drawn) shows the end.
        return new IntRect(s.X, s.Y, Math.Max(w, 1), Math.Max(h, 1));
    }

    // ---- WM_NCHITTEST click-through ----
    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        const int WM_NCHITTEST = 0x0084;
        const int HTTRANSPARENT = -1;
        const int HTCLIENT = 1;
        if (msg != WM_NCHITTEST) return IntPtr.Zero;
        int px = PxX((short)(lParam.ToInt32() & 0xFFFF));
        int py = PxY((short)((lParam.ToInt32() >> 16) & 0xFFFF));
        // lParam is screen coords; convert to window-local by subtracting window origin.
        px -= (int)Math.Round((Left) * _scaleX);
        py -= (int)Math.Round((Top) * _scaleY);
        if (_steps is not null)
        {
            foreach (var s in _steps)
            {
                if (OverlayHitTest.HitTest(RectOf(s), new IntPoint(px, py), HandleSize) != HitRegion.None)
                {
                    handled = true;
                    return (IntPtr)HTCLIENT;
                }
            }
        }
        handled = true;
        return (IntPtr)HTTRANSPARENT;
    }

    // ---- Drag editing ----
    private ActionStep? _dragStep;
    private HitRegion _dragRegion;
    private Point _dragOriginDip;
    private IntRect _dragStartRect;

    private void OnMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (_steps is null) return;
        var dip = e.GetPosition(Surface);
        int px = PxX(dip.X), py = PxY(dip.Y);
        for (int i = 0; i < _steps.Count; i++)
        {
            var region = OverlayHitTest.HitTest(RectOf(_steps[i]), new IntPoint(px, py), HandleSize);
            if (region != HitRegion.None)
            {
                _dragStep = _steps[i]; _dragStepIndex = i; _dragRegion = region; _dragOriginDip = dip;
                _dragStartRect = RectOf(_dragStep);
                Surface.CaptureMouse();
                e.Handled = true;
                return;
            }
        }
    }

    private void OnMouseMove(object sender, MouseEventArgs e)
    {
        if (_dragStep is null || !Surface.IsMouseCaptured) return;
        var dip = e.GetPosition(Surface);
        double dx = PxX(dip.X - _dragOriginDip.X);
        double dy = PxY(dip.Y - _dragOriginDip.Y);
        var r = _dragStartRect;
        switch (_dragRegion)
        {
            case HitRegion.Body:
                _dragStep.X = r.X + (int)dx;
                _dragStep.Y = r.Y + (int)dy;
                break;
            case HitRegion.CornerTL:
                _dragStep.X = r.X + (int)dx; _dragStep.Width = Math.Max(1, r.Width - (int)dx);
                _dragStep.Y = r.Y + (int)dy; _dragStep.Height = Math.Max(1, r.Height - (int)dy);
                break;
            case HitRegion.CornerTR:
                _dragStep.Y = r.Y + (int)dy; _dragStep.Height = Math.Max(1, r.Height - (int)dy);
                _dragStep.Width = Math.Max(1, r.Width + (int)dx);
                break;
            case HitRegion.CornerBL:
                _dragStep.X = r.X + (int)dx; _dragStep.Width = Math.Max(1, r.Width - (int)dx);
                _dragStep.Height = Math.Max(1, r.Height + (int)dy);
                break;
            case HitRegion.CornerBR:
                _dragStep.Width = Math.Max(1, r.Width + (int)dx);
                _dragStep.Height = Math.Max(1, r.Height + (int)dy);
                break;
        }
        Redraw();
    }

    private void OnMouseUp(object sender, MouseButtonEventArgs e)
    {
        if (_dragStep is not null && _dragStepIndex >= 0)
            _stepMutated?.Invoke(_dragStepIndex);
        _dragStep = null; _dragStepIndex = -1;
        Surface.ReleaseMouseCapture();
    }
}
```

- [ ] **Step 3: 编译确认**

Run: `dotnet build AutoMouse.sln`
Expected: 成功（WPF xaml + code-behind 编译通过）。

- [ ] **Step 4: 手动验证（无单测）**

Run: `dotnet run --project AutoMouse`
验证清单（暂用 Task 10 接好后的入口；若 Task 10 未完成可先跳过本步到 Task 10 后回头验证）：
1. F9 录制几次点击 → F9 停止 → overlay 弹出，每个点击处有半透明矩形 + 角点手柄，相邻矩形间有半透明连线。
2. 在矩形空白处点击 → 穿透到桌面（不弹回）。
3. 拖矩形主体 → 平移；拖角点 → 缩放；DataGrid 的 X/Y 实时同步。
4. 完成/保存后 overlay 消失。

- [ ] **Step 5: 提交**

```bash
git add Overlay/OverlayWindow.xaml Overlay/OverlayWindow.xaml.cs
git commit -m "feat(overlay): topmost transparent editor window with NCHITTEST click-through"
```

---

## Task 10: `AppState.Editing` + VM 接线 + 工具栏

**Files:**
- Modify: `ViewModels/AppState.cs`
- Modify: `ViewModels/MainViewModel.cs`
- Modify: `MainWindow.xaml`

**Interfaces:**
- Consumes: `OverlayWindow`（T9）。
- Produces: 工作流 `Record→Stop→Editing(overlay)→Finish/Save→Idle→F10`。

- [ ] **Step 1: 加 `Editing` 状态**

替换 `ViewModels/AppState.cs`：

```csharp
namespace AutoMouse.ViewModels;

public enum AppState { Idle, Recording, Playing, Editing }
```

- [ ] **Step 2: VM 接线**

在 `MainViewModel.cs`：
- 加字段：`private Overlay.OverlayWindow? _overlay;`
- `StopRecord()` 改为录制后进入 Editing（若有步骤）：

```csharp
    private void StopRecord()
    {
        _recorder.Stop();
        if (Steps.Count > 0)
        {
            State = AppState.Editing;
            ShowOverlay();
            Status = $"已录制 {Steps.Count} 步 · 拖拽矩形调整范围，完成后点「完成编辑」";
        }
        else
        {
            State = AppState.Idle;
            Status = "未捕获任何点击/滚动";
        }
    }

    private void ShowOverlay()
    {
        _overlay ??= new Overlay.OverlayWindow();
        _overlay.Bind(Steps, RefreshEditedStep);
        if (!_overlay.IsVisible) _overlay.Show();
    }

    private void HideOverlay()
    {
        if (_overlay is { IsVisible: true }) _overlay.Hide();
    }

    // Nudge the DataGrid: record isn't INPC so nudge by re-assigning the edited step at index.
    private void RefreshEditedStep(int index)
    {
        if (index >= 0 && index < Steps.Count) Steps[index] = Steps[index];
    }
```

- 新增命令 `FinishEdit`（在类内合适位置，与其他 `[RelayCommand]` 同区）：

```csharp
    [RelayCommand(CanExecute = nameof(IsEditing))]
    private void FinishEdit()
    {
        HideOverlay();
        State = AppState.Idle;
        Status = $"已完成编辑（{Steps.Count} 步）";
    }
    private bool IsEditing() => State == AppState.Editing;
```

- 修改 `CanPlay` 与 `PlayAsync` 入口，允许从 Editing 自动收 overlay：

```csharp
    private bool CanPlay() => (State == AppState.Idle || State == AppState.Editing) && Steps.Count > 0;

    [RelayCommand(CanExecute = nameof(CanPlay))]
    private async Task PlayAsync()
    {
        if (State == AppState.Editing) { HideOverlay(); State = AppState.Idle; }
        if (State != AppState.Idle || Steps.Count == 0) return;
        // …（原播放逻辑保持不变）…
```

- `CanRecord` 收紧为仅 Idle：

```csharp
    private bool CanRecord() => State == AppState.Idle;
```

- `CanPlay` 允许从 Editing 启动（自动收 overlay）：

```csharp
    private bool CanPlay() => (State == AppState.Idle || State == AppState.Editing) && Steps.Count > 0;
```

- `CanSaveOrLoad`：允许在 Editing 期间操作（先收 overlay）：

```csharp
    private bool CanSaveOrLoad() => State == AppState.Idle || State == AppState.Editing;
```

- `Save()` 和 `Load()` 在 Editing 中先收 overlay：

```csharp
    [RelayCommand(CanExecute = nameof(CanSaveOrLoad))]
    private void Save()
    {
        if (State == AppState.Editing) { HideOverlay(); State = AppState.Idle; }
        // …其余不变…
    }
    [RelayCommand(CanExecute = nameof(CanSaveOrLoad))]
    private void Load()
    {
        if (State == AppState.Editing) { HideOverlay(); State = AppState.Idle; }
        // …其余不变…
    }
```

- `Clear`/`AddWait`/`DeleteSelected`/`MoveUp`/`MoveDown`：仅 Idle（编辑期间用 overlay 直接改，不需要表格编辑）；保持 `IsIdle`。

- 在 `RefreshCommands()` 中追加：

```csharp
        FinishEditCommand.NotifyCanExecuteChanged();
```

> 文件内多个谓词（`IsIdle`/`HasSelection`）需相应放宽到「Idle 或 Editing」。实现时逐一把 `[RelayCommand(CanExecute = nameof(IsIdle))]` 改为新的 `IsIdleOrEditing`，保留 `IsIdle` 给播放相关不变。

- [ ] **Step 3: 工具栏加「完成编辑」按钮**

在 `MainWindow.xaml` 的 `<ToolBar>` 内，`紧急停止` 之后插入：

```xml
                <Separator/>
                <Button Content="✓ 完成编辑" Command="{Binding FinishEditCommand}"/>
```

并在 `DataGrid` 的 `CanUserAddRows` 上方确保编辑期能选行（默认即可）。可选：状态为 Editing 时给 `Window.Title` 加提示（非必须）。

- [ ] **Step 4: 编译 + 全量测试**

Run: `dotnet build AutoMouse.sln && dotnet test AutoMouse.Tests`
Expected: 构建成功，全测试通过。

- [ ] **Step 5: 手动端到端验证**

Run: `dotnet run --project AutoMouse`
1. F9 录制 3 次点击（不同位置）+ 1 次滚轮 → F9 停 → overlay 自动弹出，4 个矩形 + 连线。
2. 拖动其中一个矩形移动；拖角点缩放；确认 DataGrid X/Y/宽高同步（点选该行可见刷新）。
3. 点空白处 → 穿透到桌面。
4. 「完成编辑」→ overlay 消失，回 Idle。
5. F10 播放 → 观察鼠标沿带抖动曲线移动、落点在矩形内、每次循环落点略不同。
6. F12 紧急停止生效；保存/加载 `.json` 含矩形字段。

- [ ] **Step 6: 提交**

```bash
git add ViewModels/AppState.cs ViewModels/MainViewModel.cs MainWindow.xaml
git commit -m "feat(ui): Editing state with overlay edit phase; finish/play/save wiring"
```

---

## Task 11: README 更新 + 最终构建/测试核验

**Files:**
- Modify: `README.md`

- [ ] **Step 1: 更新 README 使用说明**

把 README 的「使用」一节更新为反映新工作流（只记点击/滚轮/拖拽；停止后弹 overlay 调矩形；播放走人手曲线）。示例替换「使用」段：

```markdown
## 使用
1. **F9** 开始录制：左/右/中键点击、双击、拖拽、滚轮都会被捕获（**纯鼠标移动不记录**）。再按 **F9** 停止。
2. 停止后自动进入**调整阶段**：屏幕最顶层出现半透明矩形（每个锚点一个）和相邻矩形间的连线。直接**拖矩形主体移动位置、拖角点改大小**（其余区域点击穿透到桌面）。点「✓ 完成编辑」退出。
3. 也可在步骤表格里编辑坐标/延迟，增删/上下移/插入等待。
4. 设置循环次数与倍速，**F10** 播放：鼠标沿带抖动的人手曲线在矩形内随机落点移动，每次循环落点略有不同。
5. **F12** 随时紧急停止（播放/录制都停）。
6. 保存/加载 `.json` 脚本（含矩形目标；旧脚本按单点兼容加载）。
```

- [ ] **Step 2: 最终核验**

Run: `dotnet build AutoMouse.sln && dotnet test AutoMouse.Tests`
Expected: 构建成功，**全部测试通过**。

- [ ] **Step 3: 提交**

```bash
git add README.md
git commit -m "docs: README for anchor-rect + human-path workflow"
```

---

## Self-Review 结论

**Spec 覆盖：**
- §3 数据模型 → Task 2（字段）、Task 6（默认矩形）、Task 7（持久化）。
- §4 矩形内随机原语 → Task 1（`IntRect.RandomPoint`）+ Task 5（落点）。
- §5 人手路径 → Task 3。
- §6 移动时长 + 缓动 → Task 4。
- §7 执行器原语 → Task 5。
- §8 播放器编排 → Task 5。
- §9 overlay + NCHITTEST + 拖拽 + 连线 → Task 8（命中）+ Task 9（窗口）。
- §10 状态机 → Task 10。
- §11 错误处理 → `Trace` 日志沿用（T5/SetCursorPos）、空录制跳过（T10）、取消检查（T5 `WalkPathAsync`）、宽高钳 `≥1`（T9）。
- §12 测试 → 各任务均含。
- §14 非目标：不做高斯落点（T1 均匀）、不做贝塞尔（T3 管道随机）、不做常驻 overlay（T9/T10 仅 Editing）。

**类型一致性：** `IntPoint`/`IntRect`（T1）贯穿 T3/T5/T8/T9；`IActionExecutor` 原语签名（T5）被 `FakeExecutor` 与 `Win32ActionExecutor` 实现、`MacroPlayer` 消费；`HitRegion`（T8）被 T9 消费；`ActionStep` 新字段（T2）被 T5/T6/T7/T9 消费。`ActionStep` 构造函数 12 参数含默认值，旧 8 参数调用点（如 `MainViewModel.AddWait`）仍编译。

**已知折中（非占位符，明确记录）：**
- overlay 的 DPI 换算假设 PerMonitor 感知；100% 单屏时为单位换算。多屏/高 DPI 下 `VirtualScreen` + `TransformToDevice` 处理。
- `ActionStep` 非 INPC，矩形编辑后 DataGrid 靠 `Steps[i]=Steps[i]` nudge 刷新（T10 `RefreshEditedStep`）。
- overlay 窗口为视图层，仅手动验证（命中逻辑已由 T8 单测覆盖）。
