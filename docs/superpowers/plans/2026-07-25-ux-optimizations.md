# AutoMouse UX 优化实现计划（双工具栏 + 随机延迟 + 移动模式）

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** 在锚点化重构基础上优化日常使用：工具栏拆录制/播放两条；保存命名按「点击数+时间」自动生成；每步延迟支持 `[min,max]` 随机；每段移动可选直线（平滑插值）或抖动（人手曲线）。

**Architecture:** 数据模型最小增量——`ActionStep` 加 `DelayMaxMs?` 与 `MoveMode?`（均可空，旧脚本/旧行为完全兼容）。新增 `StraightPath` 纯函数（对称 `HumanMousePath`）与 `PlaybackTiming.RandomDelayMs` 纯函数（可单测）。`MacroPlayer` 据每步 `MoveMode` 选路径生成器、据 `[DelayBeforeMs, DelayMaxMs]` 随机等待。主窗口工具栏拆两条，DataGrid 加「延迟最大」「移动」两列。

**Tech Stack:** C# / .NET 10 (`net10.0-windows`)，WPF，CommunityToolkit.Mvvm，xUnit，System.Text.Json。

**Spec:** `docs/superpowers/specs/2026-07-25-ux-optimizations-design.md`

## Global Constraints

- **Target framework:** `net10.0-windows`，`WinExe`，`<UseWPF>true</UseWPF>`，Nullable + ImplicitUsings 已开。
- **`DelayMaxMs?`（int?，默认 null）：** null ⇒ `max=min=DelayBeforeMs`（固定延迟，向后兼容）；`DelayMaxMs < DelayBeforeMs` ⇒ 播放钳 `max=min`。随机区间 `[min, max]` **闭区间**。
- **`MoveMode?`（enum `{ Straight, Human }`，默认 null）：** null ⇒ `Human`（抖动，向后兼容）。语义 = **「移动到本节点」的方式**（从上一节点到本节点）。`Straight` = 沿直线平滑插值、**无侧向抖动**（不是瞬移）。
- **构造函数：** 12 参数 → 14 参数，新增 `int? delayMaxMs = null` 与 `MoveMode? moveMode = null`（均默认 null），旧 8/12 参数调用点与既有测试不受影响。
- **保存命名：** `macro-{非等待类步数}steps-{yyyyMMdd-HHmm}.json`，非等待类 = `Type != Wait`。
- **工具栏：** `ToolBarTray` 内两个 `ToolBar`：左=录制/编辑（录制·完成编辑·清空·加等待·删除选中·上移·下移·保存·加载），右=播放（播放·紧急停止·循环·倍速）。
- **TDD：每个绿测试周期一次提交。**
- **Git identity：** `git -c user.name="AutoMouse" -c user.email="automouse@local" commit -m "..."`。

---

## File Structure

```
Core/
├── MoveMode.cs            (Task 1: enum)
├── ActionStep.cs          (Task 1: +DelayMaxMs?, +MoveMode?)
├── StraightPath.cs        (Task 2)
├── PlaybackTiming.cs      (Task 3: +RandomDelayMs)
└── MacroPlayer.cs         (Task 4: 随机延迟 + MoveMode 选路径)
MainWindow.xaml            (Task 5: 双工具栏 + DataGrid 两列)
ViewModels/MainViewModel.cs(Task 5: Save 默认命名)
AutoMouse.Tests/           (各任务测试)
```

---

## Task 1: `MoveMode` enum + `ActionStep` 新字段

**Files:**
- Create: `Core/MoveMode.cs`
- Modify: `Core/ActionStep.cs`
- Test: `AutoMouse.Tests/CoreModelsTests.cs`（追加）

**Interfaces:**
- Produces: `enum MoveMode { Straight, Human }`；`ActionStep.DelayMaxMs?`、`ActionStep.MoveMode?`；构造函数 14 参数（后 2 默认 null）。

- [ ] **Step 1: 追加失败测试**

在 `AutoMouse.Tests/CoreModelsTests.cs` 末尾追加（先 Read 确认结构）：

```csharp
[Fact]
public void DelayMaxMs_And_MoveMode_Default_Null()
{
    var a = new ActionStep(ActionType.LeftClick, 1, 2, MouseButton.Left, null, null, null, 0);
    Assert.Null(a.DelayMaxMs);
    Assert.Null(a.MoveMode);
}

[Fact]
public void New_Fields_Participate_In_Record_Equality()
{
    var b = new ActionStep(ActionType.LeftClick, 1, 2, MouseButton.Left, null, null, null, 0,
                          delayMaxMs: 300, moveMode: MoveMode.Straight);
    Assert.Equal(b, b with { });
    Assert.Equal(300, b.DelayMaxMs);
    Assert.Equal(MoveMode.Straight, b.MoveMode);

    var plain = new ActionStep(ActionType.LeftClick, 1, 2, MouseButton.Left, null, null, null, 0);
    Assert.NotEqual(plain, b); // null != 设置值
}
```

- [ ] **Step 2: 运行测试确认失败**

Run: `dotnet test AutoMouse.Tests --filter "FullyQualifiedName~CoreModelsTests"`
Expected: FAIL，`DelayMaxMs`/`MoveMode`/`MoveMode` 类型未定义。

- [ ] **Step 3: 创建 `Core/MoveMode.cs`**

```csharp
namespace AutoMouse.Core;

/// <summary>How the cursor travels to a step's landing point. Straight = linear interpolation; Human = jittered curve.</summary>
public enum MoveMode { Straight, Human }
```

- [ ] **Step 4: 扩展 `Core/ActionStep.cs`**

在矩形字段块后加两字段；构造函数追加两个可选参数。修改如下：

字段（在 `public int? DragEndHeight { get; set; }` 之后加）：
```csharp
    // Per-step randomized delay upper bound (ms). Null ⇒ fixed delay (= DelayBeforeMs). New in UX optimizations.
    public int? DelayMaxMs { get; set; }
    // How the cursor moves TO this step. Null ⇒ Human (jittered). New in UX optimizations.
    public MoveMode? MoveMode { get; set; }
```

构造函数（签名 + 函数体各加两处）：
```csharp
    public ActionStep(ActionType type, int x, int y, MouseButton? button,
                      int? scrollDelta, int? dragEndX, int? dragEndY, int delayBeforeMs,
                      int? width = null, int? height = null,
                      int? dragEndWidth = null, int? dragEndHeight = null,
                      int? delayMaxMs = null, MoveMode? moveMode = null)
    {
        Type = type;
        X = x; Y = y;
        Button = button;
        ScrollDelta = scrollDelta;
        DragEndX = dragEndX; DragEndY = dragEndY;
        DelayBeforeMs = delayBeforeMs;
        Width = width; Height = height;
        DragEndWidth = dragEndWidth; DragEndHeight = dragEndHeight;
        DelayMaxMs = delayMaxMs;
        MoveMode = moveMode;
    }
```

- [ ] **Step 5: 运行测试确认通过**

Run: `dotnet test AutoMouse.Tests`
Expected: 全绿（新字段默认 null，既有 record 相等仍成立）。

- [ ] **Step 6: 提交**

```bash
git add Core/MoveMode.cs Core/ActionStep.cs AutoMouse.Tests/CoreModelsTests.cs
git -c user.name="AutoMouse" -c user.email="automouse@local" commit -m "feat(core): ActionStep DelayMaxMs + MoveMode fields"
```

---

## Task 2: `StraightPath` 直线插值

**Files:**
- Create: `Core/StraightPath.cs`
- Test: `AutoMouse.Tests/StraightPathTests.cs`

**Interfaces:**
- Consumes: `IntPoint`（已有）。
- Produces: `static List<IntPoint> StraightPath.Generate(IntPoint from, IntPoint to)`。

- [ ] **Step 1: 写失败测试**

```csharp
// AutoMouse.Tests/StraightPathTests.cs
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
```

- [ ] **Step 2: 运行测试确认失败**

Run: `dotnet test AutoMouse.Tests --filter "FullyQualifiedName~StraightPathTests"`
Expected: FAIL，`StraightPath` 未定义。

- [ ] **Step 3: 写实现**

```csharp
// Core/StraightPath.cs
namespace AutoMouse.Core;

/// <summary>
/// Linear-interpolation path: waypoints evenly sampled along the straight line from→to,
/// same sampling density as HumanMousePath but with NO lateral offset. Pure function.
/// </summary>
public static class StraightPath
{
    public static List<IntPoint> Generate(IntPoint from, IntPoint to)
    {
        double dx = to.X - from.X;
        double dy = to.Y - from.Y;
        double distance = Math.Sqrt(dx * dx + dy * dy);
        if (distance < 1)
            return new List<IntPoint>();

        int n = Math.Clamp((int)Math.Round(distance / 8.0), 6, 60);
        var pts = new List<IntPoint>(n + 2) { from };
        for (int i = 1; i <= n; i++)
        {
            double t = i / (double)(n + 1);
            pts.Add(new IntPoint((int)Math.Round(from.X + dx * t), (int)Math.Round(from.Y + dy * t)));
        }
        pts.Add(to);
        return pts;
    }
}
```

- [ ] **Step 4: 运行测试确认通过**

Run: `dotnet test AutoMouse.Tests --filter "FullyQualifiedName~StraightPathTests"`
Expected: PASS（5 个测试）。

- [ ] **Step 5: 提交**

```bash
git add Core/StraightPath.cs AutoMouse.Tests/StraightPathTests.cs
git -c user.name="AutoMouse" -c user.email="automouse@local" commit -m "feat(core): StraightPath linear-interpolation generator"
```

---

## Task 3: `PlaybackTiming.RandomDelayMs` 随机延迟纯函数

**Files:**
- Modify: `Core/PlaybackTiming.cs`
- Test: `AutoMouse.Tests/DelayRangeTests.cs`

**Interfaces:**
- Consumes: `ActionStep.DelayBeforeMs`、`ActionStep.DelayMaxMs`（Task 1）。
- Produces: `static int PlaybackTiming.RandomDelayMs(ActionStep step, Random rng)`（raw 随机延迟，未除倍速）。

- [ ] **Step 1: 写失败测试**

```csharp
// AutoMouse.Tests/DelayRangeTests.cs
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
```

- [ ] **Step 2: 运行测试确认失败**

Run: `dotnet test AutoMouse.Tests --filter "FullyQualifiedName~DelayRangeTests"`
Expected: FAIL，`RandomDelayMs` 未定义。

- [ ] **Step 3: 在 `Core/PlaybackTiming.cs` 加 `RandomDelayMs`**

在 `PlaybackTiming` 类内（`ActualDelayMs` 之后）追加：

```csharp
    /// <summary>Random pre-step delay in [min, max] (inclusive). min = max(0, DelayBeforeMs);
    /// max = DelayMaxMs when it is set and greater than min, else min.</summary>
    public static int RandomDelayMs(ActionStep step, Random rng)
    {
        int min = Math.Max(0, step.DelayBeforeMs);
        int? dm = step.DelayMaxMs;
        int max = (dm is int mx && mx > min) ? mx : min;
        return min == max ? min : rng.Next(min, max + 1);
    }
```

- [ ] **Step 4: 运行测试确认通过**

Run: `dotnet test AutoMouse.Tests --filter "FullyQualifiedName~DelayRangeTests"`
Expected: PASS（5 个测试）。

- [ ] **Step 5: 提交**

```bash
git add Core/PlaybackTiming.cs AutoMouse.Tests/DelayRangeTests.cs
git -c user.name="AutoMouse" -c user.email="automouse@local" commit -m "feat(core): PlaybackTiming.RandomDelayMs [min,max] helper"
```

---

## Task 4: `MacroPlayer` 随机延迟 + MoveMode 选路径

**Files:**
- Modify: `Core/MacroPlayer.cs`
- Test: `AutoMouse.Tests/MacroPlayerTests.cs`（扩展，新增 1 个直线模式测试）

**Interfaces:**
- Consumes: `ActionStep.DelayMaxMs`/`MoveMode`（T1）、`StraightPath`（T2）、`PlaybackTiming.RandomDelayMs`（T3）。

- [ ] **Step 1: 追加失败测试（直线模式航点共线）**

在 `AutoMouse.Tests/MacroPlayerTests.cs` 的 `MacroPlayerTests` 类内追加：

```csharp
[Fact]
public async Task Straight_MoveMode_Produces_Collinear_Waypoints()
{
    var e = new FakeExecutor { Pos = new IntPoint(0, 100) };   // start on the line y=100
    var step = new ActionStep(ActionType.LeftClick, 300, 100, MouseButton.Left, null, null, null, 0)
        { MoveMode = MoveMode.Straight };
    await new MacroPlayer(e, new Random(1)).PlayAsync(
        new MacroScript { LoopCount = 1, SpeedMultiplier = 1.0, Steps = new() { step } },
        CancellationToken.None);
    // every Move waypoint lies on y=100 (no lateral jitter)
    Assert.All(e.Calls.OfType<FakeExecutor.Call.Move>(), m => Assert.Equal(100, m.Y));
}
```

- [ ] **Step 2: 运行测试确认失败**

Run: `dotnet test AutoMouse.Tests --filter "FullyQualifiedName~MacroPlayerTests"`
Expected: FAIL —— 当前 `WalkPathAsync` 恒用 `HumanMousePath`，直线模式下航点 Y 会偏离 100。

- [ ] **Step 3: 改 `Core/MacroPlayer.cs`**

3a. `PlayAsync` 内把固定延迟改为随机（约第 33-34 行）：

旧：
```csharp
                int wait = PlaybackTiming.ActualDelayMs(step, _speedMultiplier);
                if (wait > 0) await Task.Delay(wait, ct).ConfigureAwait(false);
```
新：
```csharp
                int rawDelay = PlaybackTiming.RandomDelayMs(step, _rng);
                int wait = (int)Math.Round(rawDelay / _speedMultiplier);
                if (wait > 0) await Task.Delay(wait, ct).ConfigureAwait(false);
```

3b. `WalkPathAsync` 加 `MoveMode` 参数并按模式选路径（约第 102-104 行）：

旧：
```csharp
    private async Task WalkPathAsync(IntPoint to, CancellationToken ct)
    {
        var path = HumanMousePath.Generate(_lastPoint, to, _rng);
```
新：
```csharp
    private async Task WalkPathAsync(IntPoint to, MoveMode mode, CancellationToken ct)
    {
        var path = mode == MoveMode.Straight
            ? StraightPath.Generate(_lastPoint, to)
            : HumanMousePath.Generate(_lastPoint, to, _rng);
```

3c. `MoveToLandingAsync` 与 `PlayDragAsync` 调用处传入 step 的 MoveMode。

`MoveToLandingAsync`（约第 95-100 行）：
```csharp
    private async Task MoveToLandingAsync(ActionStep step, CancellationToken ct)
    {
        var landing = SampleLanding(step.X, step.Y, step.Width, step.Height);
        await WalkPathAsync(landing, step.MoveMode ?? MoveMode.Human, ct);
        _lastPoint = landing;
    }
```

`PlayDragAsync`（约第 83-93 行）：
```csharp
    private async Task PlayDragAsync(ActionStep step, CancellationToken ct)
    {
        var mode = step.MoveMode ?? MoveMode.Human;
        var start = SampleLanding(step.X, step.Y, step.Width, step.Height);
        var end = SampleLanding(step.DragEndX ?? step.X, step.DragEndY ?? step.Y,
                                 step.DragEndWidth, step.DragEndHeight);
        await WalkPathAsync(start, mode, ct);
        _executor.SendButtonDown(MouseButton.Left);
        await WalkPathAsync(end, mode, ct);
        _executor.SendButtonUp(MouseButton.Left);
        _lastPoint = end;
    }
```

- [ ] **Step 4: 运行测试确认通过**

Run: `dotnet test AutoMouse.Tests --filter "FullyQualifiedName~MacroPlayerTests"`
Expected: PASS（含新直线测试 + 既有测试；既有测试 step 无 MoveMode → null → Human，行为不变）。

- [ ] **Step 5: 全量回归**

Run: `dotnet test AutoMouse.Tests`
Expected: 全绿。

- [ ] **Step 6: 提交**

```bash
git add Core/MacroPlayer.cs AutoMouse.Tests/MacroPlayerTests.cs
git -c user.name="AutoMouse" -c user.email="automouse@local" commit -m "feat(core): per-step random delay + MoveMode path selection"
```

---

## Task 5: 双工具栏 + DataGrid 两列 + Save 命名

**Files:**
- Modify: `MainWindow.xaml`
- Modify: `ViewModels/MainViewModel.cs`（Save 默认命名）

**Interfaces:**
- Consumes: `ActionStep.DelayMaxMs`/`MoveMode`（T1）、`MoveMode` enum（T1）。

- [ ] **Step 1: 改 `MainWindow.xaml`——双工具栏 + 两新列**

1a. 顶部加 `xmlns:core` 与 `ObjectDataProvider`（在 `<Window.Resources>` 内，`SpeedOptions` 之后）：

```xml
        xmlns:core="clr-namespace:AutoMouse.Core"
```
（加到 `<Window>` 根标签的属性里）

```xml
        <ObjectDataProvider x:Key="MoveModes" MethodName="GetValues" ObjectType="{x:Type core:MoveMode}"/>
```

1b. 把单个 `<ToolBar>` 拆成两个（替换整个 `<ToolBarTray>...</ToolBarTray>` 块）：

```xml
        <ToolBarTray DockPanel.Dock="Top">
            <ToolBar Band="0" Header="录制/编辑">
                <Button Content="● 录制 (F9)" Command="{Binding ToggleRecordCommand}" FontWeight="Bold"/>
                <Button Content="✓ 完成编辑" Command="{Binding FinishEditCommand}"/>
                <Separator/>
                <Button Content="清空" Command="{Binding ClearCommand}"/>
                <Button Content="加等待" Command="{Binding AddWaitCommand}"/>
                <Button Content="删除选中" Command="{Binding DeleteSelectedCommand}"/>
                <Button Content="↑ 上移" Command="{Binding MoveUpCommand}"/>
                <Button Content="↓ 下移" Command="{Binding MoveDownCommand}"/>
                <Separator/>
                <Button Content="保存…" Command="{Binding SaveCommand}"/>
                <Button Content="加载…" Command="{Binding LoadCommand}"/>
            </ToolBar>
            <ToolBar Band="1" Header="播放">
                <Button Content="▶ 播放 (F10)" Command="{Binding PlayCommand}" FontWeight="Bold"/>
                <Button Content="■ 紧急停止 (F12)" Command="{Binding EmergencyStopCommand}"/>
                <Separator/>
                <TextBlock Text="循环:" VerticalAlignment="Center" Margin="4,0"/>
                <TextBox Width="50" Text="{Binding LoopCount, UpdateSourceTrigger=PropertyChanged}"
                         VerticalContentAlignment="Center"/>
                <TextBlock Text="倍速:" VerticalAlignment="Center" Margin="8,0"/>
                <ComboBox Width="70" ItemsSource="{StaticResource SpeedOptions}"
                          SelectedItem="{Binding SpeedMultiplier}"/>
            </ToolBar>
        </ToolBarTray>
```

1c. DataGrid 加两列（在「延迟(ms)」列之后插「延迟最大」；在「详情」列之前插「移动」）。把 `<DataGrid.Columns>` 块替换为：

```xml
            <DataGrid.Columns>
                <DataGridTextColumn Header="类型" Binding="{Binding Type}" IsReadOnly="True" Width="110"/>
                <DataGridTextColumn Header="X" Binding="{Binding X, UpdateSourceTrigger=PropertyChanged}" Width="60"/>
                <DataGridTextColumn Header="Y" Binding="{Binding Y, UpdateSourceTrigger=PropertyChanged}" Width="60"/>
                <DataGridTextColumn Header="宽" Binding="{Binding Width, UpdateSourceTrigger=PropertyChanged, TargetNullValue=''}" Width="50"/>
                <DataGridTextColumn Header="高" Binding="{Binding Height, UpdateSourceTrigger=PropertyChanged, TargetNullValue=''}" Width="50"/>
                <DataGridTextColumn Header="终宽" Binding="{Binding DragEndWidth, UpdateSourceTrigger=PropertyChanged, TargetNullValue=''}" Width="55"/>
                <DataGridTextColumn Header="终高" Binding="{Binding DragEndHeight, UpdateSourceTrigger=PropertyChanged, TargetNullValue=''}" Width="55"/>
                <DataGridTextColumn Header="延迟(ms)" Binding="{Binding DelayBeforeMs, UpdateSourceTrigger=PropertyChanged}" Width="80"/>
                <DataGridTextColumn Header="延迟最大" Binding="{Binding DelayMaxMs, UpdateSourceTrigger=PropertyChanged, TargetNullValue=''}" Width="80"/>
                <DataGridComboBoxColumn Header="移动" Width="80"
                                        ItemsSource="{Binding Source={StaticResource MoveModes}}"
                                        SelectedItemBinding="{Binding MoveMode, UpdateSourceTrigger=PropertyChanged}"/>
                <DataGridTextColumn Header="详情" Binding="{Binding Detail}" Width="*" IsReadOnly="True"/>
            </DataGrid.Columns>
```

- [ ] **Step 2: 改 `ViewModels/MainViewModel.cs`——Save 默认命名**

找到 `Save()` 方法里的 `SaveFileDialog` 初始化行：
```csharp
        var dlg = new SaveFileDialog { Filter = "AutoMouse 脚本 (*.json)|*.json", FileName = "macro.json" };
```
替换为：
```csharp
        string defaultName = DefaultSaveFileName();
        var dlg = new SaveFileDialog { Filter = "AutoMouse 脚本 (*.json)|*.json", FileName = defaultName };
```

并在 `MainViewModel` 类内加辅助方法（放在 `Save()` 附近）：
```csharp
    private string DefaultSaveFileName()
    {
        int actionCount = Steps.Count(s => s.Type != ActionType.Wait);
        string stamp = DateTime.Now.ToString("yyyyMMdd-HHmm");
        return $"macro-{actionCount}steps-{stamp}.json";
    }
```

- [ ] **Step 3: 编译 + 全量测试**

Run: `dotnet build AutoMouse.sln && dotnet test AutoMouse.Tests`
Expected: 构建成功（0 警告 0 错误），测试全绿。

- [ ] **Step 4: 手动端到端验证**

Run: `dotnet run --project AutoMouse`
1. 工具栏分两条：左「录制/编辑」、右「播放」，命令全部可用。
2. 录制几次点击 → 停止 → 表格出现「延迟最大」「移动」两列。
3. 把某行「移动」改为「直线」，F10 播放时该段鼠标走直线（不抖）；改回「抖动」则抖动。
4. 设某行「延迟(ms)」=100、「延迟最大」=300，多次播放/循环间停顿时长在 100–300ms 随机变化。
5. 「保存…」对话框默认文件名形如 `macro-3steps-20260725-1430.json`。

- [ ] **Step 5: 提交**

```bash
git add MainWindow.xaml ViewModels/MainViewModel.cs
git -c user.name="AutoMouse" -c user.email="automouse@local" commit -m "feat(ui): dual toolbars, delay-max + move-mode columns, auto save name"
```

---

## Task 6: README 更新 + 最终核验

**Files:**
- Modify: `README.md`

- [ ] **Step 1: 更新 README**

在 README「使用」一节补充新特性：工具栏分录制/播放两条；表格可编辑「延迟最大」（与「延迟」构成随机区间）与「移动」（直线/抖动）；保存默认文件名按点击数+时间自动生成。把对应说明并入现有「使用」段。

- [ ] **Step 2: 最终核验**

Run: `dotnet build AutoMouse.sln && dotnet test AutoMouse.Tests`
Expected: 构建成功，**全部测试通过**。

- [ ] **Step 3: 提交**

```bash
git add README.md
git -c user.name="AutoMouse" -c user.email="automouse@local" commit -m "docs: README for dual toolbar + random delay + move mode"
```

---

## Self-Review 结论

**Spec 覆盖：**
- §2 工具栏拆分 → Task 5。
- §3 保存命名 → Task 5（`DefaultSaveFileName`）。
- §4 随机延迟（DelayMaxMs + RandomDelayMs + MacroPlayer 调用 + DataGrid 列）→ Task 1（字段）+ Task 3（纯函数）+ Task 4（播放）+ Task 5（列）。
- §5 移动模式（MoveMode + StraightPath + MacroPlayer 选路径 + DataGrid 列）→ Task 1（enum/字段）+ Task 2（StraightPath）+ Task 4（播放）+ Task 5（列）。
- §6 向后兼容 → 两字段可空、构造函数默认参数（Task 1）+ null→默认行为（Task 4 `?? MoveMode.Human`、Task 3 null→固定）。
- §7 错误处理 → max<min 钳（Task 3）、MoveMode 未知值兜底 `?? Human`（Task 4）。
- §8 测试 → Task 1/2/3/4 各含。

**类型一致性：** `MoveMode`（T1）贯穿 T4/T5；`ActionStep.DelayMaxMs/MoveMode`（T1）被 T3/T4/T5 消费；`StraightPath.Generate(IntPoint,IntPoint)`（T2）被 T4 调用；`PlaybackTiming.RandomDelayMs(ActionStep,Random)`（T3）被 T4 调用。`WalkPathAsync` 新签名 `(IntPoint, MoveMode, CancellationToken)` 在 T4 的三处调用（MoveToLandingAsync、PlayDragAsync 两段）一致。

**实现细化（偏离 spec 文字，已记）：**
- MoveMode 语义实现为「移动到本节点的方式」（而非 spec §5.1 字面「从本步到下一步」），更贴合 `WalkPathAsync` 在 `MoveToLandingAsync` 内调用、且对用户更直观（每行的移动列 = 怎么到这行）。行为等价。
- `StraightPath.Generate` 不带 `Random` 参数（直线无随机），spec §5.2 为对称而带，实现去掉以避免未使用参数。
- 随机延迟抽成 `PlaybackTiming.RandomDelayMs` 纯函数（spec §8 已提及），便于单测；`MacroPlayer` 调用它再除倍速。
