# AutoMouse Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Build a Windows WPF mouse-automation tool that records a series of mouse actions (via global hook) and plays them back, with manual editing, loops, speed control, and global hotkeys.

**Architecture:** Single .NET 10 WPF project, logically layered (Core pure-logic + Win32 P/Invoke + Persistence JSON + ViewModels/UI). Recording uses a global `WH_MOUSE_LL` hook whose callback only enqueues raw events; a background task aggregates them via a pure `EventAggregator`. Playback runs on a background `Task` and drives the cursor through `SetCursorPos` + `SendInput`. The pure-logic core (aggregation, timing, JSON, player loop) is unit-tested; Win32/UI layers are verified by manual integration.

**Tech Stack:** C# / .NET 10 (`net10.0-windows`), WPF, CommunityToolkit.Mvvm (MVVM source generators), xUnit, System.Text.Json.

**Spec:** `docs/superpowers/specs/2026-07-23-automouse-design.md`

## Global Constraints

- **Target framework:** `net10.0-windows` (project already on `net10.0`; must switch TFM).
- **Output type:** `WinExe` (no console window).
- **WPF enabled:** `<UseWPF>true</UseWPF>`.
- **Nullable + implicit usings:** enabled (already set).
- **Naming:** records/ PascalCase; C# 12 records for immutable value types.
- **No keyboard actions in v1** (mouse-only scope).
- **Default hotkeys:** F9 = record toggle, F10 = play, F12 = emergency stop.
- **Commit often:** one commit per task (or per green test cycle where noted).
- **Git identity** for commits if not configured globally: `-c user.name="AutoMouse" -c user.email="automouse@local"`.

---

## File Structure

```
AutoMouse/
├── AutoMouse.csproj              (modify → WPF WinExe)
├── App.xaml / App.xaml.cs        (create)
├── MainWindow.xaml / .xaml.cs    (create minimal, expand later)
├── Core/
│   ├── ActionType.cs             (Task 2)
│   ├── ActionStep.cs             (Task 2)
│   ├── MacroScript.cs            (Task 2)
│   ├── RawEvent.cs               (Task 2)
│   ├── RecordingThresholds.cs    (Task 3)
│   ├── EventAggregator.cs        (Task 3)
│   ├── PlaybackTiming.cs         (Task 4)
│   ├── IActionExecutor.cs        (Task 7)
│   ├── MacroPlayer.cs            (Task 7)
│   ├── MouseMessageTranslator.cs (Task 9)
│   ├── InputRecorder.cs          (Task 9)
│   └── HotkeyService.cs          (Task 8)
├── Win32/
│   ├── NativeMethods.cs          (Task 6)
│   ├── Win32Structs.cs           (Task 6)
│   ├── Win32Constants.cs         (Task 6)
│   ├── MouseController.cs        (Task 6)
│   └── Win32ActionExecutor.cs    (Task 7)
├── Persistence/
│   └── ScriptRepository.cs       (Task 5)
├── ViewModels/
│   └── MainViewModel.cs          (Task 10)
└── AutoMouse.Tests/
    └── AutoMouse.Tests.csproj    (Task 1) + test files per task
```

---

## Task 1: Scaffold WPF app + test project

**Goal:** Convert the console scaffold into a buildable, runnable WPF app (empty window) and add an xUnit test project wired to the solution.

**Files:**
- Modify: `AutoMouse.csproj`
- Delete: `Program.cs`
- Create: `App.xaml`, `App.xaml.cs`, `MainWindow.xaml`, `MainWindow.xaml.cs`
- Create: `AutoMouse.Tests/AutoMouse.Tests.csproj` (via template), delete its `UnitTest1.cs`

- [ ] **Step 1: Replace `AutoMouse.csproj` with WPF config**

Overwrite `AutoMouse.csproj`:

```xml
<Project Sdk="Microsoft.NET.Sdk">

  <PropertyGroup>
    <OutputType>WinExe</OutputType>
    <TargetFramework>net10.0-windows</TargetFramework>
    <ImplicitUsings>enable</ImplicitUsings>
    <Nullable>enable</Nullable>
    <UseWPF>true</UseWPF>
    <RootNamespace>AutoMouse</RootNamespace>
  </PropertyGroup>

  <ItemGroup>
    <InternalsVisibleTo Include="AutoMouse.Tests" />
  </ItemGroup>

</Project>
```

> `InternalsVisibleTo` lets the test project reference the `internal` Win32 P/Invoke types (used by the smoke and translator tests in Tasks 6 and 9).

- [ ] **Step 2: Delete the console entry point**

Run:
```bash
git rm Program.cs
```

- [ ] **Step 3: Create `App.xaml`**

```xml
<Application x:Class="AutoMouse.App"
             xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
             xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
             StartupUri="MainWindow.xaml">
    <Application.Resources>
    </Application.Resources>
</Application>
```

- [ ] **Step 4: Create `App.xaml.cs`**

```csharp
using System.Windows;

namespace AutoMouse;

public partial class App : Application
{
}
```

- [ ] **Step 5: Create minimal `MainWindow.xaml`**

(This is expanded in Task 11.)

```xml
<Window x:Class="AutoMouse.MainWindow"
        xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
        xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
        Title="AutoMouse" Height="500" Width="820"
        WindowStartupLocation="CenterScreen">
    <Grid>
        <TextBlock Text="AutoMouse (scaffold)" HorizontalAlignment="Center" VerticalAlignment="Center" FontSize="20"/>
    </Grid>
</Window>
```

- [ ] **Step 6: Create `MainWindow.xaml.cs`**

```csharp
using System.Windows;

namespace AutoMouse;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
    }
}
```

- [ ] **Step 7: Build the WPF app**

Run: `dotnet build AutoMouse.sln`
Expected: BUILD SUCCEEDED (the WPF app compiles and an empty window entry point exists).

- [ ] **Step 8: Create the xUnit test project and wire it to the solution**

Run:
```bash
dotnet new xunit -n AutoMouse.Tests -o AutoMouse.Tests
dotnet sln AutoMouse.sln add AutoMouse.Tests/AutoMouse.Tests.csproj
dotnet add AutoMouse.Tests/AutoMouse.Tests.csproj reference AutoMouse.csproj
rm AutoMouse.Tests/UnitTest1.cs
```

- [ ] **Step 9: Set the test project TFM to match (Windows)**

Edit `AutoMouse.Tests/AutoMouse.Tests.csproj` `<TargetFramework>` from `net10.0` to `net10.0-windows`:

```xml
<TargetFramework>net10.0-windows</TargetFramework>
```

- [ ] **Step 10: Build everything (tests compile against empty project)**

Run: `dotnet build AutoMouse.sln`
Expected: BUILD SUCCEEDED for both projects, 0 tests (no test files yet).

- [ ] **Step 11: Commit**

```bash
git add -A
git commit -m "build: scaffold WPF app + xUnit test project"
```

---

## Task 2: Core data models

**Goal:** Define the action types, the immutable `ActionStep` record, the `MacroScript` container, and the raw hook-event record. These are the foundation every later task consumes.

**Files:**
- Create: `Core/ActionType.cs`, `Core/ActionStep.cs`, `Core/MacroScript.cs`, `Core/RawEvent.cs`
- Test: `AutoMouse.Tests/CoreModelsTests.cs`

**Interfaces:**
- Produces: `ActionType` (enum: `MouseMove, LeftClick, RightClick, MiddleClick, DoubleClick, Drag, Scroll, Wait`), `MouseButton` (enum: `Left, Right, Middle`), `ActionStep` (record), `MacroScript` (class), `RawEvent` (record) + `RawEventType` (enum).

- [ ] **Step 1: Write the failing test**

Create `AutoMouse.Tests/CoreModelsTests.cs`:

```csharp
using AutoMouse.Core;
using Xunit;

namespace AutoMouse.Tests;

public class CoreModelsTests
{
    [Fact]
    public void ActionStep_Is_ValueEqual_Record()
    {
        var a = new ActionStep(ActionType.LeftClick, 10, 20, MouseButton.Left, null, null, null, 100);
        var b = new ActionStep(ActionType.LeftClick, 10, 20, MouseButton.Left, null, null, null, 100);
        Assert.Equal(a, b);
        Assert.True(a == b);
    }

    [Fact]
    public void MacroScript_Has_Sensible_Defaults()
    {
        var s = new MacroScript();
        Assert.Equal("Untitled", s.Name);
        Assert.Empty(s.Steps);
        Assert.Equal(1, s.LoopCount);
        Assert.Equal(1.0, s.SpeedMultiplier);
    }

    [Fact]
    public void RawEvent_Captures_Event_Fields()
    {
        var e = new RawEvent(RawEventType.LeftDown, 5, 6, 0, 12345L);
        Assert.Equal(RawEventType.LeftDown, e.Type);
        Assert.Equal(5, e.X);
        Assert.Equal(12345L, e.TimestampMs);
    }
}
```

- [ ] **Step 2: Run test to verify it fails (compile error — types missing)**

Run: `dotnet test AutoMouse.Tests --filter "FullyQualifiedName~CoreModelsTests"`
Expected: FAIL / compile error (namespace `AutoMouse.Core` not found).

- [ ] **Step 3: Create `Core/ActionType.cs`**

```csharp
namespace AutoMouse.Core;

public enum ActionType
{
    MouseMove,
    LeftClick,
    RightClick,
    MiddleClick,
    DoubleClick,
    Drag,
    Scroll,
    Wait,
}

public enum MouseButton
{
    Left,
    Right,
    Middle,
}
```

- [ ] **Step 4: Create `Core/ActionStep.cs`**

A `record` (for value equality used by tests and JSON round-trip) with **mutable `set` properties** so WPF two-way binding can write edits back, plus a read-only `Detail` summary for the grid. `Detail` is `[JsonIgnore]` so it never pollutes the script file.

```csharp
using System.Text.Json.Serialization;

namespace AutoMouse.Core;

/// <summary>One recorded/edited operation. Record value equality; mutable for data binding.</summary>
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
                      int? scrollDelta, int? dragEndX, int? dragEndY, int delayBeforeMs)
    {
        Type = type;
        X = x;
        Y = y;
        Button = button;
        ScrollDelta = scrollDelta;
        DragEndX = dragEndX;
        DragEndY = dragEndY;
        DelayBeforeMs = delayBeforeMs;
    }
}
```

- [ ] **Step 5: Create `Core/MacroScript.cs`**

```csharp
namespace AutoMouse.Core;

public sealed class MacroScript
{
    public string Name { get; set; } = "Untitled";
    public List<ActionStep> Steps { get; set; } = new();
    /// <summary>Loop count. 0 = infinite.</summary>
    public int LoopCount { get; set; } = 1;
    /// <summary>Playback speed multiplier (&gt;0). Actual delay = DelayBeforeMs / SpeedMultiplier.</summary>
    public double SpeedMultiplier { get; set; } = 1.0;
}
```

- [ ] **Step 6: Create `Core/RawEvent.cs`**

```csharp
namespace AutoMouse.Core;

public enum RawEventType
{
    MouseMove,
    LeftDown,
    LeftUp,
    RightDown,
    RightUp,
    MiddleDown,
    MiddleUp,
    Wheel,
}

/// <summary>A raw low-level mouse-hook event captured by the recorder.</summary>
public sealed record RawEvent(RawEventType Type, int X, int Y, int ScrollDelta, long TimestampMs);
```

- [ ] **Step 7: Run test to verify it passes**

Run: `dotnet test AutoMouse.Tests --filter "FullyQualifiedName~CoreModelsTests"`
Expected: PASS (3 tests).

- [ ] **Step 8: Commit**

```bash
git add -A
git commit -m "feat(core): action step, macro script, raw event models"
```

---

## Task 3: EventAggregator (the recording brain)

**Goal:** Implement the pure function that turns a stream of raw hook events into a list of `ActionStep`s — applying move compression, click/drag detection, double-click merging, scroll, and inter-step delays. This is the most logic-heavy, most-tested component.

**Files:**
- Create: `Core/RecordingThresholds.cs`, `Core/EventAggregator.cs`
- Test: `AutoMouse.Tests/EventAggregatorTests.cs`

**Interfaces:**
- Consumes: `RawEvent`/`RawEventType`/`ActionStep`/`ActionType`/`MouseButton` (Task 2).
- Produces: `RecordingThresholds` (static const thresholds), `EventAggregator.Aggregate(IEnumerable<RawEvent>) → IReadOnlyList<ActionStep>`.

Thresholds (from spec §12): MoveDistance=5px, MoveTime=50ms, ClickMove=5px, ClickTime=500ms, DoubleClickTime=400ms, DoubleClickMove=5px.

- [ ] **Step 1: Write the failing tests**

Create `AutoMouse.Tests/EventAggregatorTests.cs`:

```csharp
using AutoMouse.Core;
using Xunit;

namespace AutoMouse.Tests;

public class EventAggregatorTests
{
    private static IReadOnlyList<ActionStep> Aggregate(params RawEvent[] events) =>
        EventAggregator.Aggregate(events);

    [Fact]
    public void Single_Left_Click_Becomes_LeftClick_With_Zero_Delay()
    {
        var steps = Aggregate(
            new RawEvent(RawEventType.LeftDown, 10, 10, 0, 0),
            new RawEvent(RawEventType.LeftUp, 10, 10, 0, 10));
        var s = Assert.Single(steps);
        Assert.Equal(ActionType.LeftClick, s.Type);
        Assert.Equal(10, s.X);
        Assert.Equal(0, s.DelayBeforeMs);
    }

    [Fact]
    public void Left_Drag_Becomes_Drag_Step()
    {
        var steps = Aggregate(
            new RawEvent(RawEventType.LeftDown, 10, 10, 0, 0),
            new RawEvent(RawEventType.LeftUp, 200, 200, 0, 200));
        var s = Assert.Single(steps);
        Assert.Equal(ActionType.Drag, s.Type);
        Assert.Equal(10, s.X);
        Assert.Equal(10, s.Y);
        Assert.Equal(200, s.DragEndX);
        Assert.Equal(200, s.DragEndY);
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
        Assert.Equal(110, steps[1].DelayBeforeMs); // up2(120) - up1(10): consistent per-step AbsTime convention
    }

    [Fact]
    public void Scroll_Event_Becomes_Scroll_Step_With_Delta()
    {
        var steps = Aggregate(new RawEvent(RawEventType.Wheel, 50, 50, 120, 0));
        var s = Assert.Single(steps);
        Assert.Equal(ActionType.Scroll, s.Type);
        Assert.Equal(120, s.ScrollDelta);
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
    public void Moves_Within_Threshold_Are_Compressed()
    {
        // First move emits; subsequent tiny, fast moves are skipped; a far move emits.
        var steps = Aggregate(
            new RawEvent(RawEventType.MouseMove, 0, 0, 0, 0),
            new RawEvent(RawEventType.MouseMove, 1, 1, 0, 10),   // dist ~1 < 5, time 10 < 50 -> skip
            new RawEvent(RawEventType.MouseMove, 2, 2, 0, 20),   // dist ~2 < 5, time 20 < 50 -> skip
            new RawEvent(RawEventType.MouseMove, 100, 100, 0, 200)); // dist large -> emit
        Assert.Equal(2, steps.Count);
        Assert.All(steps, s => Assert.Equal(ActionType.MouseMove, s.Type));
        Assert.Equal(0, steps[0].X);
        Assert.Equal(100, steps[1].X);
        Assert.Equal(200, steps[1].DelayBeforeMs); // 200 - 0
    }

    [Fact]
    public void Move_Emits_On_Time_Threshold_Even_If_Close()
    {
        var steps = Aggregate(
            new RawEvent(RawEventType.MouseMove, 0, 0, 0, 0),
            new RawEvent(RawEventType.MouseMove, 1, 1, 0, 60)); // dist small but time 60 >= 50 -> emit
        Assert.Equal(2, steps.Count);
    }

    [Fact]
    public void Up_Without_Down_Is_Ignored()
    {
        var steps = Aggregate(new RawEvent(RawEventType.LeftUp, 10, 10, 0, 0));
        Assert.Empty(steps);
    }

    [Fact]
    public void Empty_Input_Produces_Empty_Output()
    {
        Assert.Empty(Aggregate());
    }
}
```

- [ ] **Step 2: Run tests to verify they fail**

Run: `dotnet test AutoMouse.Tests --filter "FullyQualifiedName~EventAggregatorTests"`
Expected: FAIL (compile error — `EventAggregator` not found).

- [ ] **Step 3: Create `Core/RecordingThresholds.cs`**

```csharp
namespace AutoMouse.Core;

public static class RecordingThresholds
{
    public const int MoveDistancePx = 5;
    public const int MoveTimeMs = 50;
    public const int ClickMovePx = 5;
    public const int ClickTimeMs = 500;
    public const int DoubleClickTimeMs = 400;
    public const int DoubleClickMovePx = 5;
}
```

- [ ] **Step 4: Create `Core/EventAggregator.cs`**

```csharp
namespace AutoMouse.Core;

/// <summary>
/// Pure function: converts a raw hook-event stream into a list of action steps.
/// Three passes: (1) primitive steps with absolute times, (2) double-click merge, (3) delay assignment.
/// </summary>
public static class EventAggregator
{
    private sealed record AggStep(
        ActionType Type, int X, int Y, MouseButton? Button,
        int? ScrollDelta, int? DragEndX, int? DragEndY, long AbsTimeMs);

    public static IReadOnlyList<ActionStep> Aggregate(IEnumerable<RawEvent> events)
    {
        var primitives = new List<AggStep>();
        int? lastMoveX = null, lastMoveY = null;
        long? lastMoveTime = null;
        var downs = new Dictionary<MouseButton, (int X, int Y, long T)>();

        foreach (var e in events)
        {
            switch (e.Type)
            {
                case RawEventType.MouseMove:
                    bool far = lastMoveX is null
                        || Distance(e.X, e.Y, lastMoveX!.Value, lastMoveY!.Value) >= RecordingThresholds.MoveDistancePx;
                    bool stale = lastMoveTime is null
                        || (e.TimestampMs - lastMoveTime.Value) >= RecordingThresholds.MoveTimeMs;
                    if (far || stale)
                    {
                        primitives.Add(new AggStep(ActionType.MouseMove, e.X, e.Y, null, null, null, null, e.TimestampMs));
                        lastMoveX = e.X; lastMoveY = e.Y; lastMoveTime = e.TimestampMs;
                    }
                    break;

                case RawEventType.LeftDown:
                    downs[MouseButton.Left] = (e.X, e.Y, e.TimestampMs); break;
                case RawEventType.RightDown:
                    downs[MouseButton.Right] = (e.X, e.Y, e.TimestampMs); break;
                case RawEventType.MiddleDown:
                    downs[MouseButton.Middle] = (e.X, e.Y, e.TimestampMs); break;

                case RawEventType.LeftUp:
                    ResolveUp(MouseButton.Left, e, primitives, downs); break;
                case RawEventType.RightUp:
                    ResolveUp(MouseButton.Right, e, primitives, downs); break;
                case RawEventType.MiddleUp:
                    ResolveUp(MouseButton.Middle, e, primitives, downs); break;

                case RawEventType.Wheel:
                    primitives.Add(new AggStep(ActionType.Scroll, e.X, e.Y, null, e.ScrollDelta, null, null, e.TimestampMs));
                    break;
            }
        }

        var merged = MergeDoubleClicks(primitives);
        return AssignDelays(merged);
    }

    private static void ResolveUp(MouseButton button, RawEvent e, List<AggStep> primitives,
        Dictionary<MouseButton, (int X, int Y, long T)> downs)
    {
        if (!downs.TryGetValue(button, out var down))
            return;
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
            primitives.Add(new AggStep(type, e.X, e.Y, button, null, null, null, e.TimestampMs));
        }
        else if (button == MouseButton.Left && !sameSpot)
        {
            primitives.Add(new AggStep(ActionType.Drag, down.X, down.Y, MouseButton.Left, null, e.X, e.Y, e.TimestampMs));
        }
        else
        {
            // right/middle with movement -> single click at release position (no drag for R/M in v1)
            var type = button == MouseButton.Right ? ActionType.RightClick : ActionType.MiddleClick;
            primitives.Add(new AggStep(type, e.X, e.Y, button, null, null, null, e.TimestampMs));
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
            result.Add(new ActionStep(s.Type, s.X, s.Y, s.Button, s.ScrollDelta, s.DragEndX, s.DragEndY, delay));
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

- [ ] **Step 5: Run tests to verify they pass**

Run: `dotnet test AutoMouse.Tests --filter "FullyQualifiedName~EventAggregatorTests"`
Expected: PASS (all 10 tests).

- [ ] **Step 6: Run the full suite to confirm nothing regressed**

Run: `dotnet test AutoMouse.Tests`
Expected: PASS (all tests green).

- [ ] **Step 7: Commit**

```bash
git add -A
git commit -m "feat(core): EventAggregator turns raw events into action steps"
```

---

## Task 4: PlaybackTiming

**Goal:** A tiny pure helper that computes the actual wait for a step given the speed multiplier. Keeps the player free of arithmetic and is unit-testable.

**Files:**
- Create: `Core/PlaybackTiming.cs`
- Test: `AutoMouse.Tests/PlaybackTimingTests.cs`

**Interfaces:**
- Consumes: `ActionStep` (Task 2).
- Produces: `PlaybackTiming.ActualDelayMs(ActionStep, double) → int`.

- [ ] **Step 1: Write the failing test**

Create `AutoMouse.Tests/PlaybackTimingTests.cs`:

```csharp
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
```

- [ ] **Step 2: Run test to verify it fails**

Run: `dotnet test AutoMouse.Tests --filter "FullyQualifiedName~PlaybackTimingTests"`
Expected: FAIL (compile error — `PlaybackTiming` not found).

- [ ] **Step 3: Create `Core/PlaybackTiming.cs`**

```csharp
namespace AutoMouse.Core;

public static class PlaybackTiming
{
    /// <summary>Actual milliseconds to wait before a step, honoring the playback speed multiplier.</summary>
    public static int ActualDelayMs(ActionStep step, double speedMultiplier)
    {
        if (speedMultiplier <= 0) speedMultiplier = 1.0;
        int raw = Math.Max(0, step.DelayBeforeMs);
        return (int)Math.Round(raw / speedMultiplier);
    }
}
```

- [ ] **Step 4: Run test to verify it passes**

Run: `dotnet test AutoMouse.Tests --filter "FullyQualifiedName~PlaybackTimingTests"`
Expected: PASS (5 tests).

- [ ] **Step 5: Commit**

```bash
git add -A
git commit -m "feat(core): PlaybackTiming delay/speed helper"
```

---

## Task 5: ScriptRepository (JSON persistence)

**Goal:** Save/load `MacroScript` as JSON with full round-trip fidelity. `ActionStep` is a single record with nullable fields, so no polymorphism is needed — nulls are omitted on write and restored on read.

**Files:**
- Create: `Persistence/ScriptRepository.cs`
- Test: `AutoMouse.Tests/ScriptRepositoryTests.cs`

**Interfaces:**
- Consumes: `MacroScript`, `ActionStep` (Task 2).
- Produces: `ScriptRepository.ToJson(MacroScript) → string`, `.FromJson(string) → MacroScript`, `.Save(MacroScript, string)`, `.Load(string) → MacroScript`.

- [ ] **Step 1: Write the failing test**

Create `AutoMouse.Tests/ScriptRepositoryTests.cs`:

```csharp
using AutoMouse.Core;
using AutoMouse.Persistence;
using Xunit;

namespace AutoMouse.Tests;

public class ScriptRepositoryTests
{
    private static MacroScript Sample()
    {
        var script = new MacroScript { Name = "demo", LoopCount = 3, SpeedMultiplier = 2.0 };
        script.Steps.Add(new ActionStep(ActionType.MouseMove, 10, 20, null, null, null, null, 0));
        script.Steps.Add(new ActionStep(ActionType.LeftClick, 10, 20, MouseButton.Left, null, null, null, 100));
        script.Steps.Add(new ActionStep(ActionType.Drag, 5, 5, MouseButton.Left, null, 80, 90, 250));
        script.Steps.Add(new ActionStep(ActionType.Scroll, 50, 50, null, 120, null, null, 0));
        return script;
    }

    [Fact]
    public void RoundTrip_Preserves_All_Fields()
    {
        var original = Sample();
        var roundTripped = ScriptRepository.FromJson(ScriptRepository.ToJson(original));

        Assert.Equal(original.Name, roundTripped.Name);
        Assert.Equal(original.LoopCount, roundTripped.LoopCount);
        Assert.Equal(original.SpeedMultiplier, roundTripped.SpeedMultiplier);
        Assert.Equal(original.Steps.Count, roundTripped.Steps.Count);
        Assert.Equal(original.Steps, roundTripped.Steps); // record value equality
    }

    [Fact]
    public void Json_Omits_Null_Optional_Fields()
    {
        var script = new MacroScript();
        script.Steps.Add(new ActionStep(ActionType.LeftClick, 1, 2, MouseButton.Left, null, null, null, 10));
        string json = ScriptRepository.ToJson(script);
        Assert.DoesNotContain("ScrollDelta", json);
        Assert.DoesNotContain("DragEndX", json);
    }
}
```

- [ ] **Step 2: Run test to verify it fails**

Run: `dotnet test AutoMouse.Tests --filter "FullyQualifiedName~ScriptRepositoryTests"`
Expected: FAIL (compile error — `ScriptRepository` not found).

- [ ] **Step 3: Create `Persistence/ScriptRepository.cs`**

```csharp
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using AutoMouse.Core;

namespace AutoMouse.Persistence;

public static class ScriptRepository
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    public static string ToJson(MacroScript script) => JsonSerializer.Serialize(script, Options);

    public static MacroScript FromJson(string json) =>
        JsonSerializer.Deserialize<MacroScript>(json) ?? new MacroScript();

    public static void Save(MacroScript script, string path) =>
        File.WriteAllText(path, ToJson(script));

    public static MacroScript Load(string path) => FromJson(File.ReadAllText(path));
}
```

- [ ] **Step 4: Run test to verify it passes**

Run: `dotnet test AutoMouse.Tests --filter "FullyQualifiedName~ScriptRepositoryTests"`
Expected: PASS (2 tests).

- [ ] **Step 5: Commit**

```bash
git add -A
git commit -m "feat(persistence): JSON script save/load with round-trip fidelity"
```

---

## Task 6: Win32 interop + MouseController

**Goal:** All P/Invoke declarations (hooks, SendInput, cursor, hotkeys, metrics), the native structs/constants, and a `MouseController` that performs each action type via `SetCursorPos` + `SendInput`. Not unit-testable beyond a smoke test; verify by compile + a cursor round-trip test.

**Files:**
- Create: `Win32/NativeMethods.cs`, `Win32/Win32Structs.cs`, `Win32/Win32Constants.cs`, `Win32/MouseController.cs`
- Test: `AutoMouse.Tests/MouseControllerSmokeTests.cs`

**Interfaces:**
- Produces: `NativeMethods` (P/Invoke), `POINT`/`MSLLHOOKSTRUCT`/`MOUSEINPUT`/`INPUT`/`INPUTUNION` (structs), `Win32Constants` (ints), `MouseController.MoveTo/Click/DoubleClick/Drag/Scroll`.

- [ ] **Step 1: Create `Win32/Win32Constants.cs`**

```csharp
namespace AutoMouse.Win32;

internal static class Win32Constants
{
    public const int WH_MOUSE_LL = 14;

    // Low-level mouse hook messages
    public const int WM_MOUSEMOVE = 0x0200;
    public const int WM_LBUTTONDOWN = 0x0201;
    public const int WM_LBUTTONUP = 0x0202;
    public const int WM_RBUTTONDOWN = 0x0204;
    public const int WM_RBUTTONUP = 0x0205;
    public const int WM_MBUTTONDOWN = 0x0207;
    public const int WM_MBUTTONUP = 0x0208;
    public const int WM_MOUSEWHEEL = 0x020A;

    // SendInput
    public const uint INPUT_MOUSE = 0;
    public const uint MOUSEEVENTF_MOVE = 0x0001;
    public const uint MOUSEEVENTF_LEFTDOWN = 0x0002;
    public const uint MOUSEEVENTF_LEFTUP = 0x0004;
    public const uint MOUSEEVENTF_RIGHTDOWN = 0x0008;
    public const uint MOUSEEVENTF_RIGHTUP = 0x0010;
    public const uint MOUSEEVENTF_MIDDLEDOWN = 0x0020;
    public const uint MOUSEEVENTF_MIDDLEUP = 0x0040;
    public const uint MOUSEEVENTF_WHEEL = 0x0800;

    // Hotkeys
    public const int WM_HOTKEY = 0x0312;
    public const uint VK_F9 = 0x78;
    public const uint VK_F10 = 0x79;
    public const uint VK_F12 = 0x7B;
}
```

- [ ] **Step 2: Create `Win32/Win32Structs.cs`**

```csharp
using System.Runtime.InteropServices;

namespace AutoMouse.Win32;

[StructLayout(LayoutKind.Sequential)]
public struct POINT
{
    public int X;
    public int Y;
}

[StructLayout(LayoutKind.Sequential)]
public struct MSLLHOOKSTRUCT
{
    public POINT pt;
    public uint mouseData;
    public uint flags;
    public uint time;       // event time, ms since boot (same clock as GetTickCount)
    public IntPtr dwExtraInfo;
}

[StructLayout(LayoutKind.Sequential)]
public struct MOUSEINPUT
{
    public int dx;
    public int dy;
    public uint mouseData;
    public uint dwFlags;
    public uint time;
    public IntPtr dwExtraInfo;
}

[StructLayout(LayoutKind.Sequential)]
public struct INPUT
{
    public uint type;
    public INPUTUNION u;
}

[StructLayout(LayoutKind.Explicit)]
public struct INPUTUNION
{
    [FieldOffset(0)]
    public MOUSEINPUT mi;
}
```

- [ ] **Step 3: Create `Win32/NativeMethods.cs`**

```csharp
using System.Runtime.InteropServices;

namespace AutoMouse.Win32;

internal static class NativeMethods
{
    public delegate IntPtr LowLevelMouseProc(int nCode, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll", SetLastError = true)]
    public static extern IntPtr SetWindowsHookEx(int idHook, LowLevelMouseProc lpfn, IntPtr hMod, uint dwThreadId);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool UnhookWindowsHookEx(IntPtr hhk);

    [DllImport("user32.dll")]
    public static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    public static extern IntPtr GetModuleHandle(string? lpModuleName);

    [DllImport("user32.dll", SetLastError = true)]
    public static extern uint SendInput(uint nInputs, INPUT[] pInputs, int cbSize);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool GetCursorPos(out POINT lpPoint);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool SetCursorPos(int x, int y);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool UnregisterHotKey(IntPtr hWnd, int id);
}
```

- [ ] **Step 4: Create `Win32/MouseController.cs`**

```csharp
using System.Runtime.InteropServices;
using AutoMouse.Core;

namespace AutoMouse.Win32;

/// <summary>Performs concrete mouse actions via SetCursorPos + SendInput.</summary>
internal static class MouseController
{
    public static void MoveTo(int x, int y) => NativeMethods.SetCursorPos(x, y);

    public static void Click(MouseButton button, int x, int y)
    {
        NativeMethods.SetCursorPos(x, y);
        var (down, up) = ButtonFlags(button);
        Send(down);
        Send(up);
    }

    public static void DoubleClick(int x, int y)
    {
        NativeMethods.SetCursorPos(x, y);
        var (down, up) = ButtonFlags(MouseButton.Left);
        Send(down); Send(up); Send(down); Send(up);
    }

    public static void Drag(int fromX, int fromY, int toX, int toY)
    {
        NativeMethods.SetCursorPos(fromX, fromY);
        Send(Win32Constants.MOUSEEVENTF_LEFTDOWN);
        NativeMethods.SetCursorPos(toX, toY);
        Send(Win32Constants.MOUSEEVENTF_LEFTUP);
    }

    public static void Scroll(int x, int y, int delta)
    {
        NativeMethods.SetCursorPos(x, y);
        Send(Win32Constants.MOUSEEVENTF_WHEEL, (uint)delta);
    }

    private static (uint down, uint up) ButtonFlags(MouseButton b) => b switch
    {
        MouseButton.Left => (Win32Constants.MOUSEEVENTF_LEFTDOWN, Win32Constants.MOUSEEVENTF_LEFTUP),
        MouseButton.Right => (Win32Constants.MOUSEEVENTF_RIGHTDOWN, Win32Constants.MOUSEEVENTF_RIGHTUP),
        _ => (Win32Constants.MOUSEEVENTF_MIDDLEDOWN, Win32Constants.MOUSEEVENTF_MIDDLEUP),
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
                    dx = 0, dy = 0,
                    mouseData = mouseData,
                    dwFlags = flags,
                    time = 0,
                    dwExtraInfo = IntPtr.Zero,
                }
            }
        };
        NativeMethods.SendInput(1, new[] { input }, Marshal.SizeOf<INPUT>());
    }
}
```

- [ ] **Step 5: Write a smoke test (cursor round-trip; requires a desktop session)**

Create `AutoMouse.Tests/MouseControllerSmokeTests.cs`:

```csharp
using System.Runtime.InteropServices;
using AutoMouse.Win32;
using Xunit;

namespace AutoMouse.Tests;

/// <summary>
/// Smoke test: SetCursorPos then GetCursorPos should round-trip. Only meaningful when run
/// on a real desktop session (not headless CI). Skipped if it cannot set the cursor.
/// </summary>
public class MouseControllerSmokeTests
{
    [Fact]
    public void SetCursorPos_And_GetCursorPos_RoundTrip()
    {
        // Move to a deterministic position inside the primary monitor.
        if (!NativeMethods.SetCursorPos(100, 100))
        {
            // No interactive desktop / no permission: skip gracefully.
            return;
        }
        Assert.True(NativeMethods.GetCursorPos(out var p));
        Assert.Equal(100, p.X);
        Assert.Equal(100, p.Y);
    }
}
```

- [ ] **Step 6: Build to verify P/Invoke compiles**

Run: `dotnet build AutoMouse.sln`
Expected: BUILD SUCCEEDED.

- [ ] **Step 7: Run tests (smoke test passes on desktop; others still green)**

Run: `dotnet test AutoMouse.Tests`
Expected: PASS.

- [ ] **Step 8: Commit**

```bash
git add -A
git commit -m "feat(win32): P/Invoke layer + MouseController actions"
```

---

## Task 7: MacroPlayer (testable via injected executor)

**Goal:** Iterate a script's steps, honor delay/speed, loop (incl. infinite), report progress, and cancel cleanly. Win32 is hidden behind an `IActionExecutor` so the loop logic is unit-tested with a fake.

**Files:**
- Create: `Core/IActionExecutor.cs`, `Core/MacroPlayer.cs`, `Win32/Win32ActionExecutor.cs`
- Test: `AutoMouse.Tests/MacroPlayerTests.cs`

**Interfaces:**
- Consumes: `MacroScript`, `ActionStep`, `PlaybackTiming` (Task 4), `MouseController` (Task 6).
- Produces: `IActionExecutor.Execute(ActionStep)`, `MacroPlayer.PlayAsync(MacroScript, CancellationToken, IProgress<PlaybackProgress>?)`, `PlaybackProgress` (record), `Win32ActionExecutor`.

- [ ] **Step 1: Write the failing tests**

Create `AutoMouse.Tests/MacroPlayerTests.cs`:

```csharp
using AutoMouse.Core;
using Xunit;

namespace AutoMouse.Tests;

/// <summary>Fake executor that records the steps it was asked to perform.</summary>
internal sealed class FakeExecutor : IActionExecutor
{
    public List<ActionStep> Executed { get; } = new();
    public void Execute(ActionStep step) => Executed.Add(step);
}

public class MacroPlayerTests
{
    private static ActionStep Click(int x, int delay = 0) =>
        new(ActionType.LeftClick, x, x, MouseButton.Left, null, null, null, delay);

    private static MacroScript Script(int loop, params ActionStep[] steps) =>
        new() { LoopCount = loop, SpeedMultiplier = 1.0, Steps = steps.ToList() };

    [Fact]
    public async Task Plays_All_Steps_In_Order()
    {
        var exec = new FakeExecutor();
        var player = new MacroPlayer(exec);
        await player.PlayAsync(Script(1, Click(1), Click(2), Click(3)), CancellationToken.None);
        Assert.Equal(new[] { 1, 2, 3 }, exec.Executed.Select(s => s.X).ToArray());
    }

    [Fact]
    public async Task Loops_The_Step_Sequence()
    {
        var exec = new FakeExecutor();
        var player = new MacroPlayer(exec);
        await player.PlayAsync(Script(2, Click(1), Click(2)), CancellationToken.None);
        Assert.Equal(new[] { 1, 2, 1, 2 }, exec.Executed.Select(s => s.X).ToArray());
    }

    [Fact]
    public async Task Pre_Cancelled_Token_Throws_And_Executes_Nothing()
    {
        var exec = new FakeExecutor();
        var player = new MacroPlayer(exec);
        var cts = new CancellationTokenSource();
        cts.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => player.PlayAsync(Script(1, Click(1)), cts.Token));
        Assert.Empty(exec.Executed);
    }

    [Fact]
    public async Task Reports_Progress_For_Each_Step()
    {
        var exec = new FakeExecutor();
        var player = new MacroPlayer(exec);
        var reports = new List<PlaybackProgress>();
        // Deterministic IProgress (synchronous Report) — avoids Progress<T>'s
        // thread-pool indirection which would make this test flaky.
        IProgress<PlaybackProgress> progress = new InlineProgress<PlaybackProgress>(reports.Add);
        await player.PlayAsync(Script(1, Click(1), Click(2)), CancellationToken.None, progress);
        Assert.Equal(2, reports.Count);
        Assert.Equal(0, reports[0].StepIndex);
        Assert.Equal(1, reports[1].StepIndex);
        Assert.Equal(2, reports[0].TotalSteps);
    }

    [Fact]
    public async Task Infinite_Loop_Stops_On_Cancellation()
    {
        var exec = new FakeExecutor();
        var player = new MacroPlayer(exec);
        var cts = new CancellationTokenSource();
        // delay=5 keeps the loop bounded (a delay-0 step would busy-spin millions of times).
        var play = player.PlayAsync(Script(0, Click(1, delay: 5)), cts.Token); // 0 = infinite
        await Task.Delay(120);
        cts.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => play);
        Assert.NotEmpty(exec.Executed); // at least one loop ran
    }

    private sealed class InlineProgress<T> : IProgress<T>
    {
        private readonly Action<T> _action;
        public InlineProgress(Action<T> action) => _action = action;
        public void Report(T value) => _action(value);
    }
}
```

- [ ] **Step 2: Run tests to verify they fail**

Run: `dotnet test AutoMouse.Tests --filter "FullyQualifiedName~MacroPlayerTests"`
Expected: FAIL (compile error — `IActionExecutor`/`MacroPlayer` not found).

- [ ] **Step 3: Create `Core/IActionExecutor.cs`**

```csharp
namespace AutoMouse.Core;

/// <summary>Performs a single action step. Abstracted so the player loop is unit-testable.</summary>
public interface IActionExecutor
{
    void Execute(ActionStep step);
}

public sealed record PlaybackProgress(int StepIndex, int TotalSteps, int LoopIndex);
```

- [ ] **Step 4: Create `Core/MacroPlayer.cs`**

```csharp
namespace AutoMouse.Core;

public sealed class MacroPlayer
{
    private readonly IActionExecutor _executor;

    public MacroPlayer(IActionExecutor executor) => _executor = executor;
    public MacroPlayer() : this(new Win32.Win32ActionExecutor()) { }

    public async Task PlayAsync(MacroScript script, CancellationToken ct, IProgress<PlaybackProgress>? progress = null)
    {
        int totalLoops = script.LoopCount <= 0 ? int.MaxValue : script.LoopCount;
        int n = script.Steps.Count;

        for (int loop = 0; loop < totalLoops; loop++)
        {
            for (int i = 0; i < n; i++)
            {
                ct.ThrowIfCancellationRequested();
                var step = script.Steps[i];
                progress?.Report(new PlaybackProgress(i, n, loop));

                int wait = PlaybackTiming.ActualDelayMs(step, script.SpeedMultiplier);
                if (wait > 0)
                    await Task.Delay(wait, ct).ConfigureAwait(false);

                ct.ThrowIfCancellationRequested();
                _executor.Execute(step);
            }
        }
    }
}
```

- [ ] **Step 5: Create `Win32/Win32ActionExecutor.cs`**

```csharp
using AutoMouse.Core;

namespace AutoMouse.Win32;

/// <summary>Default executor backed by MouseController (SetCursorPos + SendInput).</summary>
internal sealed class Win32ActionExecutor : IActionExecutor
{
    public void Execute(ActionStep step)
    {
        switch (step.Type)
        {
            case ActionType.MouseMove:
                MouseController.MoveTo(step.X, step.Y);
                break;
            case ActionType.LeftClick:
                MouseController.Click(MouseButton.Left, step.X, step.Y);
                break;
            case ActionType.RightClick:
                MouseController.Click(MouseButton.Right, step.X, step.Y);
                break;
            case ActionType.MiddleClick:
                MouseController.Click(MouseButton.Middle, step.X, step.Y);
                break;
            case ActionType.DoubleClick:
                MouseController.DoubleClick(step.X, step.Y);
                break;
            case ActionType.Drag:
                MouseController.Drag(step.X, step.Y, step.DragEndX ?? step.X, step.DragEndY ?? step.Y);
                break;
            case ActionType.Scroll:
                MouseController.Scroll(step.X, step.Y, step.ScrollDelta ?? 0);
                break;
            case ActionType.Wait:
                break; // the delay before this step already waited
        }
    }
}
```

- [ ] **Step 6: Run tests to verify they pass**

Run: `dotnet test AutoMouse.Tests --filter "FullyQualifiedName~MacroPlayerTests"`
Expected: PASS (5 tests).

- [ ] **Step 7: Commit**

```bash
git add -A
git commit -m "feat(core): MacroPlayer with cancellable looping and progress"
```

---

## Task 8: HotkeyService

**Goal:** Register global hotkeys (F9/F10/F12) against the main window's HWND and raise `HotkeyAction` events. WPF-coupled (uses `HwndSource`); verified by manual integration.

**Files:**
- Create: `Core/HotkeyService.cs`
- No unit test (requires HWND + real hotkey registration); manual verify in Task 11.

**Interfaces:**
- Consumes: `NativeMethods`, `Win32Constants` (Task 6).
- Produces: `HotkeyAction` (enum: `RecordToggle, Play, EmergencyStop`), `HotkeyService.Attach(IntPtr)`, `.RegisterDefaults()`, `.Dispose()`, event `Triggered`.

- [ ] **Step 1: Create `Core/HotkeyService.cs`**

```csharp
using System.Windows.Interop;
using AutoMouse.Win32;

namespace AutoMouse.Core;

public enum HotkeyAction { RecordToggle, Play, EmergencyStop }

public sealed class HotkeyService : IDisposable
{
    private IntPtr _hwnd;
    private HwndSource? _source;
    private readonly Dictionary<int, HotkeyAction> _map = new();

    public event Action<HotkeyAction>? Triggered;

    public void Attach(IntPtr hwnd)
    {
        _hwnd = hwnd;
        _source = HwndSource.FromHwnd(hwnd);
        _source?.AddHook(WndProc);
    }

    public void RegisterDefaults()
    {
        Register(1, 0, Win32Constants.VK_F9, HotkeyAction.RecordToggle);
        Register(2, 0, Win32Constants.VK_F10, HotkeyAction.Play);
        Register(3, 0, Win32Constants.VK_F12, HotkeyAction.EmergencyStop);
    }

    private void Register(int id, uint modifiers, uint key, HotkeyAction action)
    {
        _map[id] = action;
        NativeMethods.RegisterHotKey(_hwnd, id, modifiers, key);
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == Win32Constants.WM_HOTKEY)
        {
            int id = wParam.ToInt32();
            if (_map.TryGetValue(id, out var action))
                Triggered?.Invoke(action);
        }
        return IntPtr.Zero;
    }

    public void Dispose()
    {
        foreach (var id in _map.Keys)
            NativeMethods.UnregisterHotKey(_hwnd, id);
        _map.Clear();
        _source?.RemoveHook(WndProc);
        _source = null;
    }
}
```

- [ ] **Step 2: Build to verify it compiles**

Run: `dotnet build AutoMouse.sln`
Expected: BUILD SUCCEEDED.

- [ ] **Step 3: Commit**

```bash
git add -A
git commit -m "feat(core): HotkeyService for global F9/F10/F12"
```

---

## Task 9: InputRecorder

**Goal:** Install the global `WH_MOUSE_LL` hook, enqueue raw events in the callback (fast), aggregate them on a background timer, and post step snapshots to the UI. The message-translation logic is extracted as a pure, tested method.

**Files:**
- Create: `Core/MouseMessageTranslator.cs`, `Core/InputRecorder.cs`
- Test: `AutoMouse.Tests/MouseMessageTranslatorTests.cs`

**Interfaces:**
- Consumes: `NativeMethods`, `Win32Constants`, `MSLLHOOKSTRUCT`, `RawEvent`, `EventAggregator` (Tasks 2, 3, 6).
- Produces: `MouseMessageTranslator.Translate(int msg, uint mouseData) → (RawEventType?, int)`, `InputRecorder.Start/Stop/Dispose`, event `StepsUpdated(IReadOnlyList<ActionStep>)`.

- [ ] **Step 1: Write the failing test for the translator**

Create `AutoMouse.Tests/MouseMessageTranslatorTests.cs`:

```csharp
using AutoMouse.Core;
using AutoMouse.Win32;
using Xunit;

namespace AutoMouse.Tests;

public class MouseMessageTranslatorTests
{
    [Theory]
    [InlineData(Win32Constants.WM_MOUSEMOVE, RawEventType.MouseMove)]
    [InlineData(Win32Constants.WM_LBUTTONDOWN, RawEventType.LeftDown)]
    [InlineData(Win32Constants.WM_LBUTTONUP, RawEventType.LeftUp)]
    [InlineData(Win32Constants.WM_RBUTTONDOWN, RawEventType.RightDown)]
    [InlineData(Win32Constants.WM_RBUTTONUP, RawEventType.RightUp)]
    [InlineData(Win32Constants.WM_MBUTTONDOWN, RawEventType.MiddleDown)]
    [InlineData(Win32Constants.WM_MBUTTONUP, RawEventType.MiddleUp)]
    public void Maps_Window_Messages_To_RawEventTypes(int msg, RawEventType expected)
    {
        var (type, _) = MouseMessageTranslator.Translate(msg, 0);
        Assert.Equal(expected, type);
    }

    [Fact]
    public void Wheel_Delta_Read_From_High_Word()
    {
        // mouseData high word = 120 (one notch up): 120 << 16 = 0x00780000
        uint mouseData = (uint)120 << 16;
        var (type, delta) = MouseMessageTranslator.Translate(Win32Constants.WM_MOUSEWHEEL, mouseData);
        Assert.Equal(RawEventType.Wheel, type);
        Assert.Equal(120, delta);
    }

    [Fact]
    public void Negative_Wheel_Delta_Is_Signed()
    {
        // high word 0xFF88 as int16 = -120
        uint mouseData = unchecked((uint)(short)-120) << 16;
        var (_, delta) = MouseMessageTranslator.Translate(Win32Constants.WM_MOUSEWHEEL, mouseData);
        Assert.Equal(-120, delta);
    }

    [Fact]
    public void Unknown_Message_Returns_Null()
    {
        var (type, _) = MouseMessageTranslator.Translate(0x9999, 0);
        Assert.Null(type);
    }
}
```

- [ ] **Step 2: Run test to verify it fails**

Run: `dotnet test AutoMouse.Tests --filter "FullyQualifiedName~MouseMessageTranslatorTests"`
Expected: FAIL (compile error — `MouseMessageTranslator` not found).

- [ ] **Step 3: Create `Core/MouseMessageTranslator.cs`**

```csharp
using AutoMouse.Win32;

namespace AutoMouse.Core;

/// <summary>Pure mapping from a low-level-hook window message to a RawEvent.</summary>
public static class MouseMessageTranslator
{
    public static (RawEventType? Type, int ScrollDelta) Translate(int msg, uint mouseData)
    {
        return msg switch
        {
            Win32Constants.WM_MOUSEMOVE => (RawEventType.MouseMove, 0),
            Win32Constants.WM_LBUTTONDOWN => (RawEventType.LeftDown, 0),
            Win32Constants.WM_LBUTTONUP => (RawEventType.LeftUp, 0),
            Win32Constants.WM_RBUTTONDOWN => (RawEventType.RightDown, 0),
            Win32Constants.WM_RBUTTONUP => (RawEventType.RightUp, 0),
            Win32Constants.WM_MBUTTONDOWN => (RawEventType.MiddleDown, 0),
            Win32Constants.WM_MBUTTONUP => (RawEventType.MiddleUp, 0),
            Win32Constants.WM_MOUSEWHEEL => (RawEventType.Wheel, (short)((mouseData >> 16) & 0xFFFF)),
            _ => (null, 0),
        };
    }
}
```

- [ ] **Step 4: Run translator test to verify it passes**

Run: `dotnet test AutoMouse.Tests --filter "FullyQualifiedName~MouseMessageTranslatorTests"`
Expected: PASS (4 tests / ~10 inline cases).

- [ ] **Step 5: Create `Core/InputRecorder.cs`**

```csharp
using System.Collections.Concurrent;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Threading;
using AutoMouse.Win32;

namespace AutoMouse.Core;

public sealed class InputRecorder : IDisposable
{
    private IntPtr _hook = IntPtr.Zero;
    private NativeMethods.LowLevelMouseProc? _proc; // keep delegate alive (GC)
    private readonly ConcurrentQueue<RawEvent> _events = new();
    private readonly SynchronizationContext _syncCtx;
    private CancellationTokenSource? _cts;
    private Task? _loop;

    /// <summary>Raised on the captured (UI) thread with the current aggregated step list.</summary>
    public event Action<IReadOnlyList<ActionStep>>? StepsUpdated;

    public bool IsRecording => _hook != IntPtr.Zero;

    public InputRecorder()
    {
        _syncCtx = SynchronizationContext.Current ?? new SynchronizationContext();
    }

    public void Start()
    {
        if (IsRecording) return;
        while (_events.TryDequeue(out _)) { }

        _proc = HookCallback;
        IntPtr hMod = NativeMethods.GetModuleHandle(null);
        _hook = NativeMethods.SetWindowsHookEx(Win32Constants.WH_MOUSE_LL, _proc, hMod, 0);
        if (_hook == IntPtr.Zero)
            throw new Win32Exception(Marshal.GetLastWin32Error(), "Failed to install low-level mouse hook.");

        _cts = new CancellationTokenSource();
        _loop = Task.Run(() => AggregationLoopAsync(_cts.Token));
    }

    public void Stop()
    {
        if (!IsRecording) return;
        NativeMethods.UnhookWindowsHookEx(_hook);
        _hook = IntPtr.Zero;

        _cts?.Cancel();
        try { _loop?.Wait(); } catch { /* aggregation loop cancelled */ }

        PublishSnapshot(); // final pass (applies double-click merge)
    }

    private async Task AggregationLoopAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try { await Task.Delay(100, ct).ConfigureAwait(false); }
            catch (TaskCanceledException) { break; }
            PublishSnapshot();
        }
    }

    private void PublishSnapshot()
    {
        var snapshot = _events.ToArray();
        var steps = EventAggregator.Aggregate(snapshot);
        _syncCtx.Post(_ => StepsUpdated?.Invoke(steps), null);
    }

    private IntPtr HookCallback(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode >= 0)
        {
            var info = Marshal.PtrToStructure<MSLLHOOKSTRUCT>(lParam);
            var (type, scroll) = MouseMessageTranslator.Translate(wParam.ToInt32(), info.mouseData);
            if (type.HasValue)
                _events.Enqueue(new RawEvent(type.Value, info.pt.X, info.pt.Y, scroll, info.time));
        }
        return NativeMethods.CallNextHookEx(_hook, nCode, wParam, lParam);
    }

    public void Dispose()
    {
        if (IsRecording) Stop();
    }
}
```

- [ ] **Step 6: Build to verify it compiles**

Run: `dotnet build AutoMouse.sln`
Expected: BUILD SUCCEEDED.

- [ ] **Step 7: Run full test suite**

Run: `dotnet test AutoMouse.Tests`
Expected: PASS.

- [ ] **Step 8: Commit**

```bash
git add -A
git commit -m "feat(core): InputRecorder global hook + message translator"
```

---

## Task 10: MainViewModel

**Goal:** Orchestrate recorder/player/hotkeys/repository, expose an observable step list and state, and provide commands for record/play/stop/clear/edit/save/load. Adds the CommunityToolkit.Mvvm dependency.

**Files:**
- Modify: `AutoMouse.csproj` (add package)
- Create: `ViewModels/MainViewModel.cs`, `ViewModels/AppState.cs`
- No unit test (heavy WPF/orchestration); verified manually in Task 11/12.

**Interfaces:**
- Consumes: `InputRecorder`, `MacroPlayer`, `HotkeyService`, `ScriptRepository`, `MacroScript` (earlier tasks).
- Produces: `MainViewModel` (bindable), `AppState` (enum).

- [ ] **Step 1: Add CommunityToolkit.Mvvm**

Run: `dotnet add AutoMouse.csproj package CommunityToolkit.Mvvm`
Expected: package added (latest 8.x). Verify it appears in `AutoMouse.csproj`.

- [ ] **Step 2: Create `ViewModels/AppState.cs`**

```csharp
namespace AutoMouse.ViewModels;

public enum AppState { Idle, Recording, Playing }
```

- [ ] **Step 3: Create `ViewModels/MainViewModel.cs`**

```csharp
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Threading;
using System.Windows;
using AutoMouse.Core;
using AutoMouse.Persistence;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Win32;

namespace AutoMouse.ViewModels;

public partial class MainViewModel : ObservableObject, IDisposable
{
    private readonly InputRecorder _recorder = new();
    private readonly MacroPlayer _player = new();
    private readonly HotkeyService _hotkeys = new();
    private CancellationTokenSource? _playCts;

    public ObservableCollection<ActionStep> Steps { get; } = new();

    [ObservableProperty] private AppState _state = AppState.Idle;
    [ObservableProperty] private int _loopCount = 1;
    [ObservableProperty] private double _speedMultiplier = 1.0;
    [ObservableProperty] private ActionStep? _selectedStep;
    [ObservableProperty] private int _currentStepIndex = -1;
    [ObservableProperty] private string _status = "空闲 (F9 录制 · F10 播放 · F12 紧急停止)";

    public MainViewModel()
    {
        _recorder.StepsUpdated += OnStepsUpdated;
        _hotkeys.Triggered += OnHotkey;
        Steps.CollectionChanged += (_, _) => RefreshCommands();
    }

    public void AttachHotkeys(IntPtr hwnd)
    {
        _hotkeys.Attach(hwnd);
        _hotkeys.RegisterDefaults();
    }

    private void OnHotkey(HotkeyAction action)
    {
        // WndProc runs on the UI thread already.
        switch (action)
        {
            case HotkeyAction.RecordToggle: ToggleRecordCommand.Execute(null); break;
            case HotkeyAction.Play: PlayCommand.Execute(null); break;
            case HotkeyAction.EmergencyStop: EmergencyStopCommand.Execute(null); break;
        }
    }

    private void OnStepsUpdated(IReadOnlyList<ActionStep> steps)
    {
        Steps.Clear();
        foreach (var s in steps) Steps.Add(s);
        // Branch on state: the final snapshot arrives via an async Post AFTER Stop()
        // sets State=Idle, so it must read "已录制" (not "录制中") with the correct count.
        Status = State == AppState.Recording
            ? $"录制中 · 已捕获 {Steps.Count} 步"
            : $"已录制 {Steps.Count} 步";
    }

    [RelayCommand(CanExecute = nameof(CanRecord))]
    private void ToggleRecord()
    {
        if (State == AppState.Recording) StopRecord();
        else StartRecord();
    }
    private bool CanRecord() => State != AppState.Playing;

    private void StartRecord()
    {
        if (State != AppState.Idle) return;
        try
        {
            Steps.Clear();
            _recorder.Start();
            State = AppState.Recording;
            Status = "录制中…（移动/点击/滚动都会被记录，再按 F9 停止）";
        }
        catch (Win32Exception ex)
        {
            Status = $"录制启动失败：{ex.Message}";
        }
    }

    private void StopRecord()
    {
        _recorder.Stop();
        State = AppState.Idle;
        Status = $"已录制 {Steps.Count} 步";
    }

    [RelayCommand(CanExecute = nameof(CanPlay))]
    private async Task PlayAsync()
    {
        if (State != AppState.Idle || Steps.Count == 0) return;
        State = AppState.Playing;
        _playCts = new CancellationTokenSource();

        var script = new MacroScript
        {
            Steps = Steps.ToList(),
            LoopCount = LoopCount,
            SpeedMultiplier = SpeedMultiplier,
        };

        try
        {
            var progress = new Progress<PlaybackProgress>(p =>
            {
                CurrentStepIndex = p.StepIndex;
                Status = $"播放中 · 第 {p.StepIndex + 1}/{p.TotalSteps} 步（循环 {p.LoopIndex + 1}）";
            });
            await _player.PlayAsync(script, _playCts.Token, progress);
            Status = "播放完成";
        }
        catch (OperationCanceledException)
        {
            Status = "已停止";
        }
        finally
        {
            State = AppState.Idle;
            CurrentStepIndex = -1;
        }
    }
    private bool CanPlay() => State == AppState.Idle && Steps.Count > 0;

    [RelayCommand]
    private void EmergencyStop()
    {
        _playCts?.Cancel();
        if (State == AppState.Recording) StopRecord();
        Status = "已紧急停止";
    }

    [RelayCommand(CanExecute = nameof(IsIdle))]
    private void Clear()
    {
        Steps.Clear();
        Status = "已清空";
    }

    [RelayCommand(CanExecute = nameof(IsIdle))]
    private void AddWait()
    {
        Steps.Add(new ActionStep(ActionType.Wait, 0, 0, null, null, null, null, 500));
        Status = $"已添加等待步骤（共 {Steps.Count} 步）";
    }

    [RelayCommand(CanExecute = nameof(HasSelection))]
    private void DeleteSelected()
    {
        if (SelectedStep is null) return;
        Steps.Remove(SelectedStep);
        Status = $"已删除（剩余 {Steps.Count} 步）";
    }

    [RelayCommand(CanExecute = nameof(HasSelection))]
    private void MoveUp()
    {
        if (SelectedStep is null) return;
        int i = Steps.IndexOf(SelectedStep);
        if (i <= 0) return;
        (Steps[i - 1], Steps[i]) = (Steps[i], Steps[i - 1]);
        SelectedStep = Steps[i - 1];
    }

    [RelayCommand(CanExecute = nameof(HasSelection))]
    private void MoveDown()
    {
        if (SelectedStep is null) return;
        int i = Steps.IndexOf(SelectedStep);
        if (i < 0 || i >= Steps.Count - 1) return;
        (Steps[i + 1], Steps[i]) = (Steps[i], Steps[i + 1]);
        SelectedStep = Steps[i + 1];
    }

    [RelayCommand(CanExecute = nameof(IsIdle))]
    private void Save()
    {
        var dlg = new SaveFileDialog { Filter = "AutoMouse 脚本 (*.json)|*.json", FileName = "macro.json" };
        if (dlg.ShowDialog() != true) return;
        var script = new MacroScript
        {
            Name = Path.GetFileNameWithoutExtension(dlg.FileName),
            Steps = Steps.ToList(),
            LoopCount = LoopCount,
            SpeedMultiplier = SpeedMultiplier,
        };
        ScriptRepository.Save(script, dlg.FileName);
        Status = $"已保存到 {dlg.FileName}";
    }

    [RelayCommand(CanExecute = nameof(IsIdle))]
    private void Load()
    {
        var dlg = new OpenFileDialog { Filter = "AutoMouse 脚本 (*.json)|*.json" };
        if (dlg.ShowDialog() != true) return;
        var script = ScriptRepository.Load(dlg.FileName);
        Steps.Clear();
        foreach (var s in script.Steps) Steps.Add(s);
        LoopCount = script.LoopCount;
        SpeedMultiplier = script.SpeedMultiplier;
        Status = $"已加载 {Steps.Count} 步";
    }

    private bool IsIdle() => State == AppState.Idle;
    private bool HasSelection() => State == AppState.Idle && SelectedStep is not null;

    // Refresh command availability when state/selection changes.
    partial void OnStateChanged(AppState value) => RefreshCommands();
    partial void OnSelectedStepChanged(ActionStep? value) => RefreshCommands();
    partial void OnLoopCountChanged(int value) => RefreshCommands();
    private void RefreshCommands()
    {
        ToggleRecordCommand.NotifyCanExecuteChanged();
        PlayCommand.NotifyCanExecuteChanged();
        ClearCommand.NotifyCanExecuteChanged();
        DeleteSelectedCommand.NotifyCanExecuteChanged();
        MoveUpCommand.NotifyCanExecuteChanged();
        MoveDownCommand.NotifyCanExecuteChanged();
        SaveCommand.NotifyCanExecuteChanged();
        LoadCommand.NotifyCanExecuteChanged();
        AddWaitCommand.NotifyCanExecuteChanged();
    }

    public void Dispose()
    {
        _playCts?.Cancel();
        _recorder.Dispose();
        _hotkeys.Dispose();
    }
}
```

- [ ] **Step 4: Build to verify it compiles**

Run: `dotnet build AutoMouse.sln`
Expected: BUILD SUCCEEDED.

- [ ] **Step 5: Commit**

```bash
git add -A
git commit -m "feat(ui): MainViewModel orchestration + commands"
```

---

## Task 11: MainWindow UI + wiring

**Goal:** Build the UI (toolbar + editable step DataGrid + status bar), wire the ViewModel, attach hotkeys to the window HWND, and ensure disposal on close. (`ActionStep.Detail` already exists from Task 2, so the grid's 详情 column just binds to it.)

**Files:**
- Modify (replace): `MainWindow.xaml`, `MainWindow.xaml.cs`

> Design note: the **类型** column is read-only text in v1. To change a step's type, delete and re-add it. X / Y / 延迟 are editable inline (these are mutable `set` properties on the record, so two-way binding writes back). Current-step highlight during playback is shown in the status bar only (per-row highlighting is a later enhancement). Editing is guarded by the ViewModel (commands are disabled while not `Idle`).

- [ ] **Step 1: Replace `MainWindow.xaml` with the final UI**

```xml
<Window x:Class="AutoMouse.MainWindow"
        xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
        xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
        xmlns:sys="clr-namespace:System;assembly=mscorlib"
        Title="AutoMouse — 鼠标自动化" Height="560" Width="900"
        WindowStartupLocation="CenterScreen">
    <Window.Resources>
        <x:Array x:Key="SpeedOptions" Type="sys:Double">
            <sys:Double>0.5</sys:Double>
            <sys:Double>1</sys:Double>
            <sys:Double>2</sys:Double>
            <sys:Double>4</sys:Double>
        </x:Array>
    </Window.Resources>

    <DockPanel>
        <!-- Toolbar -->
        <ToolBarTray DockPanel.Dock="Top">
            <ToolBar>
                <Button Content="● 录制 (F9)" Command="{Binding ToggleRecordCommand}" FontWeight="Bold"/>
                <Button Content="▶ 播放 (F10)" Command="{Binding PlayCommand}"/>
                <Button Content="■ 紧急停止 (F12)" Command="{Binding EmergencyStopCommand}"/>
                <Separator/>
                <Button Content="清空" Command="{Binding ClearCommand}"/>
                <Button Content="加等待" Command="{Binding AddWaitCommand}"/>
                <Button Content="删除选中" Command="{Binding DeleteSelectedCommand}"/>
                <Button Content="↑ 上移" Command="{Binding MoveUpCommand}"/>
                <Button Content="↓ 下移" Command="{Binding MoveDownCommand}"/>
                <Separator/>
                <Button Content="保存…" Command="{Binding SaveCommand}"/>
                <Button Content="加载…" Command="{Binding LoadCommand}"/>
                <Separator/>
                <TextBlock Text="循环:" VerticalAlignment="Center" Margin="4,0"/>
                <TextBox Width="50" Text="{Binding LoopCount, UpdateSourceTrigger=PropertyChanged}"
                         VerticalContentAlignment="Center"/>
                <TextBlock Text="倍速:" VerticalAlignment="Center" Margin="8,0"/>
                <ComboBox Width="70" ItemsSource="{StaticResource SpeedOptions}"
                          SelectedItem="{Binding SpeedMultiplier}"/>
            </ToolBar>
        </ToolBarTray>

        <!-- Status bar -->
        <StatusBar DockPanel.Dock="Bottom">
            <TextBlock Text="{Binding Status}"/>
        </StatusBar>

        <!-- Step list -->
        <DataGrid Name="StepsGrid"
                  ItemsSource="{Binding Steps}"
                  SelectedItem="{Binding SelectedStep}"
                  AutoGenerateColumns="False"
                  CanUserAddRows="False"
                  HeadersVisibility="Column"
                  GridLinesVisibility="Horizontal">
            <DataGrid.Columns>
                <DataGridTextColumn Header="类型" Binding="{Binding Type}" IsReadOnly="True" Width="110"/>
                <DataGridTextColumn Header="X" Binding="{Binding X, UpdateSourceTrigger=PropertyChanged}" Width="60"/>
                <DataGridTextColumn Header="Y" Binding="{Binding Y, UpdateSourceTrigger=PropertyChanged}" Width="60"/>
                <DataGridTextColumn Header="延迟(ms)" Binding="{Binding DelayBeforeMs, UpdateSourceTrigger=PropertyChanged}" Width="80"/>
                <DataGridTextColumn Header="详情" Binding="{Binding Detail}" Width="*" IsReadOnly="True"/>
            </DataGrid.Columns>
        </DataGrid>
    </DockPanel>
</Window>
```

- [ ] **Step 2: Replace `MainWindow.xaml.cs` with hotkey wiring + disposal**

```csharp
using System.Windows;
using System.Windows.Interop;
using AutoMouse.ViewModels;

namespace AutoMouse;

public partial class MainWindow : Window
{
    private readonly MainViewModel _vm = new();

    public MainWindow()
    {
        InitializeComponent();
        DataContext = _vm;
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        IntPtr hwnd = new WindowInteropHelper(this).Handle;
        _vm.AttachHotkeys(hwnd);
    }

    protected override void OnClosed(EventArgs e)
    {
        _vm.Dispose();
        base.OnClosed(e);
    }
}
```

- [ ] **Step 3: Build to verify the full app compiles**

Run: `dotnet build AutoMouse.sln`
Expected: BUILD SUCCEEDED.

- [ ] **Step 4: Run all tests (UI changes shouldn't break core tests)**

Run: `dotnet test AutoMouse.Tests`
Expected: PASS.

- [ ] **Step 5: Commit**

```bash
git add -A
git commit -m "feat(ui): main window toolbar, editable step grid, hotkey wiring"
```

---

## Task 12: End-to-end manual verification + README

**Goal:** Confirm the whole tool works as a user would use it, and document it. No new production code unless a manual-test bug is found.

**Files:**
- Create: `README.md`

- [ ] **Step 1: Run the app**

Run: `dotnet run --project AutoMouse`
Expected: the AutoMouse window opens with an empty step grid and the status hint.

- [ ] **Step 2: Manual test — record a sequence**

1. Press **F9**. Status → "录制中…". Move the mouse, left-click somewhere, scroll, right-click.
2. Press **F9** again to stop. Status → "已录制 N 步" and the grid fills with steps (moves compressed, clicks/drag/scroll classified).
3. Expected: two close left-clicks collapse into a `DoubleClick` only after stopping.

- [ ] **Step 3: Manual test — edit**

1. Select a row, edit its X/Y/延迟 inline.
2. Use 上移/下移/删除选中 buttons.
3. Click 加等待 to insert a Wait step.

- [ ] **Step 4: Manual test — playback**

1. Set 循环 = 2, 倍速 = 1, press **F10**.
2. The cursor replays the recorded actions twice; status shows current step.
3. Press **F12** mid-playback → playback aborts immediately (紧急停止).

- [ ] **Step 5: Manual test — save & load**

1. 保存… → pick a `.json` path → reopen → 加载… that file → steps restored (incl. loop/speed).

- [ ] **Step 6: Manual test — emergency stop while recording**

1. Press F9 to record, then F12 → recording stops and hook is released (cursor behaves normally afterward; verify no lingering global hook by closing the app cleanly).

- [ ] **Step 7: Fix any bug found, re-run the relevant step**

If a manual test fails, debug with superpowers:systematic-debugging, fix, rebuild, re-verify that step before moving on. Commit each fix.

- [ ] **Step 8: Write `README.md`**

```markdown
# AutoMouse

Windows 鼠标自动化工具：录制一系列鼠标操作并按需回放，支持手动编辑、循环、倍速和全局热键。

## 运行环境
- Windows 10/11
- .NET 10 SDK

## 构建 & 运行
```bash
dotnet build AutoMouse.sln
dotnet run --project AutoMouse
```

## 测试
```bash
dotnet test AutoMouse.Tests
```

## 使用
1. **F9** 开始/停止录制（移动、左/右/中键点击、双击、拖拽、滚轮都会被捕获，时间间隔保留）。
2. 在步骤表格里编辑坐标/延迟，或上移/下移/删除/插入等待。
3. 设置循环次数与倍速，**F10** 播放。
4. **F12** 随时紧急停止（播放/录制都停）。
5. 保存/加载 `.json` 脚本。

## 热键默认
| 键 | 功能 |
|---|---|
| F9 | 录制 开/关 |
| F10 | 播放 |
| F12 | 紧急停止 |

## 架构
见 `docs/superpowers/specs/2026-07-23-automouse-design.md`。
```

- [ ] **Step 9: Final full test + build**

Run: `dotnet build AutoMouse.sln && dotnet test AutoMouse.Tests`
Expected: BUILD SUCCEEDED + all tests PASS.

- [ ] **Step 10: Commit**

```bash
git add -A
git commit -m "docs: README + verify end-to-end flows"
```

---

## Notes for the implementer

- **Per-row editing of `ActionType`** is intentionally read-only in v1. To change a step's type, delete and re-add it. A full combo-bound type editor can be added later.
- **Current-step highlight** during playback is simplified in v1 (status bar shows the index). A row-highlight binding can be layered on later via a `DataGrid` `AlternationIndex`/`MultiBinding` approach.
- **Coordinates** are stored as virtual-screen absolute pixels; playback uses `SetCursorPos`, which is pixel-exact and multi-monitor aware.
- **Recording timing** uses the hook event's own `time` field (ms since boot) — reliable monotonic deltas.
- **Global hook cleanup** is mandatory: the `InputRecorder` and `HotkeyService` both implement `IDisposable`, disposed via `MainViewModel.Dispose()` on window close. Never leave a hook installed on app exit.
