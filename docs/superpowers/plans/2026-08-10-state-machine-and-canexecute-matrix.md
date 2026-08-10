# 状态机收拢 + CanExecute 回归矩阵 Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** 把散落的 `AppState` 赋值收拢到一张合法转移表后面（非法转移抛异常），并用一张命令×状态的回归表永久钉住所有 `[RelayCommand]` 的 `CanExecute` 契约——顺带把 `DeleteOperation` 漏认 `Editing` 的 bug 用正确方式修掉。

**Architecture:** 不引入新 `Transition()` 方法、不改写 12 处 `State =` 调用点。改为实现 CommunityToolkit 自动生成的 `partial void OnStateChanging(AppState value)` 钩子，在赋值发生前用一张静态 `HashSet<(AppState From, AppState To)>` 校验，非法即抛 `InvalidOperationException`。这样命令代码、热键路径、测试 fixture 全部自动过同一张表，零调用点改动。CanExecute 契约用一张 `Dictionary<string, bool[]>`（行=命令，列=5 个状态）表达，单个 `[Theory]` 遍历所有单元格。

**Tech Stack:** C# / .NET 10 / WPF / CommunityToolkit.Mvvm（`[ObservableProperty]`、`[RelayCommand]`）/ xUnit（`[Fact]`/`[Theory]`/`[MemberData]`）。

## Global Constraints

- 行为保持：除"非法转移现在抛异常"和"`DeleteOperation` 在 `Editing` 下可用"两处预期变化外，不改变任何现有语义。
- 所有 UI 字符串保持中文原样。
- 不改录制/播放/overlay 的运行时逻辑，只动状态校验与 CanExecute 条件。
- 测试在 `AutoMouse.Tests` 项目（xUnit），运行命令统一为 `dotnet test`。

---

## 现状证据（不要改动这些事实，只在此之上加护栏）

`ViewModels/AppState.cs`：
```csharp
public enum AppState { Idle, Recording, Paused, Playing, Editing }
```

`MainViewModel.cs` 中所有 `State = AppState.X` 赋值（13 处，来自 `grep "State = AppState"`）及其合法性：
| 行 | 代码 | 转移 | 合法? |
|---|---|---|---|
| 123 | `State = AppState.Paused;` (TogglePause, from Recording) | Recording→Paused | ✓ |
| 129 | `State = AppState.Recording;` (TogglePause, from Paused) | Paused→Recording | ✓ |
| 159 | `State = AppState.Recording;` (StartRecord, from Idle) | Idle→Recording | ✓ |
| 176 | `State = AppState.Idle;` (StopRecordCore, empty) | Recording/Paused→Idle | ✓ |
| 183 | `State = AppState.Editing;` (StopRecordCore, has steps) | Recording/Paused→Editing | ✓ |
| 188 | `State = AppState.Idle;` (StopRecordCore, overlay fail) | Recording/Paused→Idle | ✓ |
| 269 | `if (State == Editing) State = AppState.Idle;` (Play) | Editing→Idle | ✓ |
| 280 | `State = AppState.Playing;` (Play) | Idle→Playing | ✓ |
| 306 | `State = AppState.Idle;` (Play finished) | Playing→Idle | ✓ |
| 317 | `State = AppState.Idle;` (FinishEdit) | Editing→Idle | ✓ |
| 333 | `if (State == Editing) { ...; State = AppState.Idle; }` (Clear) | Editing→Idle | ✓ |
| 412 | `if (State == Editing) { ...; State = AppState.Idle; }` (Save) | Editing→Idle | ✓ |
| 447 | `if (State == Editing) { ...; State = AppState.Idle; }` (Load) | Editing→Idle | ✓ |

全部落在下面的合法转移表内 → 加护栏后是行为保持的。

---

## File Structure

- 修改：`ViewModels/MainViewModel.cs`
  - 新增：合法转移表 + `OnStateChanging` 钩子（Task 1）
  - 修改：`CanDeleteOperation`（Task 2）
- 修改：`AutoMouse.Tests/MainViewModelRecordCommandTests.cs`（Task 1：2 个 fixture 改走合法路径）
- 新增：`AutoMouse.Tests/StateTransitionTests.cs`（Task 1：合法/非法转移测试）
- 新增：`AutoMouse.Tests/CanExecuteContractTests.cs`（Task 2：契约矩阵 + 常驻可用命令钉死）

---

## Task 1: AppState 合法转移护栏

**Files:**
- Modify: `ViewModels/MainViewModel.cs`（在现有 `partial void OnStateChanged` 附近，约 560 行）
- Modify: `AutoMouse.Tests/MainViewModelRecordCommandTests.cs:35,55`
- Create: `AutoMouse.Tests/StateTransitionTests.cs`

**Interfaces:**
- Consumes: `AppState` 枚举（既有）
- Produces: `MainViewModel.OnStateChanging`（自动由 `[ObservableProperty] private AppState _state` 生成的 partial 钩子）；任何 `State = X`（含 `vm.State = X`）在非法转移时抛 `InvalidOperationException`

- [ ] **Step 1: 写非法转移应抛异常的失败测试**

创建 `AutoMouse.Tests/StateTransitionTests.cs`：

```csharp
using System;
using AutoMouse.ViewModels;

namespace AutoMouse.Tests;

public class StateTransitionTests
{
    // 合法转移不得抛异常；自转移（X→X）允许。
    [Theory]
    [InlineData(AppState.Idle,      AppState.Recording)]
    [InlineData(AppState.Idle,      AppState.Playing)]
    [InlineData(AppState.Recording, AppState.Paused)]
    [InlineData(AppState.Recording, AppState.Editing)]
    [InlineData(AppState.Recording, AppState.Idle)]
    [InlineData(AppState.Paused,    AppState.Recording)]
    [InlineData(AppState.Paused,    AppState.Editing)]
    [InlineData(AppState.Paused,    AppState.Idle)]
    [InlineData(AppState.Playing,   AppState.Idle)]
    [InlineData(AppState.Editing,   AppState.Idle)]
    public void Legal_transition_does_not_throw(AppState from, AppState to)
    {
        var vm = new MainViewModel();
        ReachState(vm, from);          // 走合法路径到达 from
        vm.State = to;                 // 一次合法转移
        Assert.Equal(to, vm.State);
    }

    [Fact]
    public void Self_transition_is_allowed()
    {
        var vm = new MainViewModel();
        vm.State = AppState.Idle;      // Idle→Idle 自转移，不得抛
        Assert.Equal(AppState.Idle, vm.State);
    }

    [Theory]
    [InlineData(AppState.Idle,   AppState.Editing)]   // 不能从空闲直接跳到编辑
    [InlineData(AppState.Idle,   AppState.Paused)]    // 不能凭空进入暂停
    [InlineData(AppState.Idle,   AppState.Playing)]   // 占位：实际合法，仅作对比；见下注
    [InlineData(AppState.Editing,AppState.Playing)]   // 编辑态不能直接播放（Play 先回 Idle）
    [InlineData(AppState.Playing,AppState.Recording)] // 播放中不能开始录制
    public void Illegal_transition_throws(AppState from, AppState to)
    {
        var vm = new MainViewModel();
        ReachState(vm, from);
        Assert.Throws<InvalidOperationException>(() => vm.State = to);
    }

    // 走合法路径把 vm 置于目标状态（Idle 从任意态可达，故先回 Idle 再前进）。
    private static void ReachState(MainViewModel vm, AppState target)
    {
        if (vm.State != AppState.Idle) vm.State = AppState.Idle;
        switch (target)
        {
            case AppState.Idle: return;
            case AppState.Recording: vm.State = AppState.Recording; return;
            case AppState.Playing:   vm.State = AppState.Playing; return;
            case AppState.Editing:   vm.State = AppState.Recording; vm.State = AppState.Editing; return;
            case AppState.Paused:    vm.State = AppState.Recording; vm.State = AppState.Paused; return;
        }
    }
}
```

> 注：上面 `Illegal_transition_throws` 里 `(Idle, Playing)` 一行是写错了——`Idle→Playing` 是合法的（`Play` 命令）。**删除该行**，只保留真正非法的 4 行：`(Idle,Editing)`、`(Idle,Paused)`、`(Editing,Playing)`、`(Playing,Recording)`。最终 InlineData 为这 4 条。

- [ ] **Step 2: 运行测试，确认失败**

运行：`dotnet test --filter "FullyQualifiedName~StateTransitionTests"`
预期：`Legal_transition_does_not_throw` 与 `Self_transition_is_allowed` **PASS**（暂无护栏，任何赋值都不抛）；`Illegal_transition_throws` **FAIL**（当前没有护栏，赋值不会抛异常）。

- [ ] **Step 3: 实现护栏——合法转移表 + `OnStateChanging` 钩子**

在 `ViewModels/MainViewModel.cs` 中，找到现有的（约 560 行）：

```csharp
    partial void OnStateChanged(AppState value) => RefreshCommands();
```

在其**正上方**插入合法转移表与钩子：

```csharp
    /// <summary>合法的 AppState 转移（有向边）。自转移（X→X）一律允许。非法转移在赋值前抛
    /// InvalidOperationException——所有 State 赋值（命令、热键、测试 fixture）都自动过这张表。</summary>
    private static readonly HashSet<(AppState From, AppState To)> LegalStateTransitions = new()
    {
        (AppState.Idle,      AppState.Recording),
        (AppState.Idle,      AppState.Playing),
        (AppState.Recording, AppState.Paused),
        (AppState.Recording, AppState.Editing),
        (AppState.Recording, AppState.Idle),
        (AppState.Paused,    AppState.Recording),
        (AppState.Paused,    AppState.Editing),
        (AppState.Paused,    AppState.Idle),
        (AppState.Playing,   AppState.Idle),
        (AppState.Editing,   AppState.Idle),
    };

    partial void OnStateChanging(AppState value)
    {
        if (value != _state && !LegalStateTransitions.Contains((_state, value)))
            throw new InvalidOperationException(
                $"非法 AppState 转移：{_state} → {value}");
    }
```

> 说明：CommunityToolkit 的 `[ObservableProperty] private AppState _state` 会生成 setter，其中在赋值前调用 `OnStateChanging(value)`。在此抛异常会阻止赋值。无需新增 `Transition()` 方法、无需改动 13 处 `State =` 调用点。

- [ ] **Step 4: 修复 2 个直接置 Paused 的既有测试 fixture**

护栏会把 `Idle→Paused`（直接赋值）判为非法。`AutoMouse.Tests/MainViewModelRecordCommandTests.cs` 里有两处直接 `vm.State = AppState.Paused;`（初始 Idle），需先经 Recording 再到 Paused。

将 `Stop_From_Paused_Goes_Idle`（约 35 行）中的：
```csharp
        var vm = NewVm();
        vm.State = AppState.Paused;
```
改为：
```csharp
        var vm = NewVm();
        vm.State = AppState.Recording;
        vm.State = AppState.Paused;
```

将 `EmergencyStop_From_Paused_Stops_Recording`（约 55 行）中的：
```csharp
        var vm = NewVm();
        vm.State = AppState.Paused;
```
改为：
```csharp
        var vm = NewVm();
        vm.State = AppState.Recording;
        vm.State = AppState.Paused;
```

> 其余 3 个测试（`TogglePause_Recording_To_Paused_And_Back` 置 Recording；`TogglePause_Cannot_Execute_When_Idle`、`Stop_Cannot_Execute_When_Idle` 置 Idle）均为合法转移，不动。

- [ ] **Step 5: 运行全部测试，确认通过**

运行：`dotnet test`
预期：全绿，含新增 `StateTransitionTests` 与修改后的 `MainViewModelRecordCommandTests`。

- [ ] **Step 6: 提交**

```bash
git add ViewModels/MainViewModel.cs AutoMouse.Tests/MainViewModelRecordCommandTests.cs AutoMouse.Tests/StateTransitionTests.cs
git commit -m "refactor(state): guard AppState transitions via OnStateChanging table"
```

---

## Task 2: CanExecute 契约矩阵 + 修复 DeleteOperation

**Files:**
- Create: `AutoMouse.Tests/CanExecuteContractTests.cs`
- Modify: `ViewModels/MainViewModel.cs:482`（`CanDeleteOperation`）

**Interfaces:**
- Consumes: Task 1 的护栏（测试中走合法路径置态）；既有各 `*Command.CanExecute(object)`
- Produces: 一张 `Contract` 表（命令×状态 → 期望 CanExecute），永久钉住契约

**契约表（行=命令；列依次 Idle, Recording, Paused, Playing, Editing）：**

| 命令 | Idle | Recording | Paused | Playing | Editing | 当前是否一致 |
|---|---|---|---|---|---|---|
| TogglePause | F | T | T | F | F | ✓ |
| StopRecord | F | T | T | F | F | ✓ |
| ToggleRecord | T | F | F | F | F | ✓ |
| Play | T | F | F | F | T | ✓ |
| FinishEdit | F | F | F | F | T | ✓ |
| Clear | T | F | F | F | T | ✓ |
| DeleteRecordStep | T | F | F | F | T | ✓ |
| Save | T | F | F | F | T | ✓ |
| Load | T | F | F | F | T | ✓ |
| **DeleteOperation** | T | F | F | F | **T** | ✗（当前 Editing=F，bug） |

> 唯一与现状冲突的单元格：`DeleteOperation × Editing = T`。矩阵会先红后绿。

- [ ] **Step 1: 写契约矩阵失败测试**

创建 `AutoMouse.Tests/CanExecuteContractTests.cs`：

```csharp
using AutoMouse.Core;
using AutoMouse.ViewModels;

namespace AutoMouse.Tests;

/// <summary>钉死所有带 CanExecute 的 [RelayCommand] 在每个 AppState 下的可用性。
/// 行=命令，列依次 Idle/Recording/Paused/Playing/Editing。任何漂移（如某命令漏认某状态）
/// 会让对应单元格变红。</summary>
public class CanExecuteContractTests
{
    // 列顺序固定。
    private static readonly AppState[] States =
    {
        AppState.Idle, AppState.Recording, AppState.Paused, AppState.Playing, AppState.Editing
    };

    private static readonly Dictionary<string, bool[]> Contract = new()
    {
        ["TogglePause"]      = new[] { false, true,  true,  false, false },
        ["StopRecord"]       = new[] { false, true,  true,  false, false },
        ["ToggleRecord"]     = new[] { true,  false, false, false, false },
        ["Play"]             = new[] { true,  false, false, false, true  },
        ["FinishEdit"]       = new[] { false, false, false, false, true  },
        ["Clear"]            = new[] { true,  false, false, false, true  },
        ["DeleteRecordStep"] = new[] { true,  false, false, false, true  },
        ["Save"]             = new[] { true,  false, false, false, true  },
        ["Load"]             = new[] { true,  false, false, false, true  },
        ["DeleteOperation"]  = new[] { true,  false, false, false, true  },
    };

    public static IEnumerable<object[]> Cases()
    {
        foreach (var (cmd, row) in Contract)
            for (int i = 0; i < States.Length; i++)
                yield return new object[] { cmd, States[i], row[i] };
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void Command_CanExecute_matches_contract(string cmd, AppState state, bool expected)
    {
        var (vm, recStep, _) = NewPopulatedVm();
        ReachState(vm, state);
        Assert.Equal(expected, CanExecute(vm, cmd, recStep));
    }

    // 非状态相关命令：在填充 fixture 下应恒可用，单独钉死。
    [Fact]
    public void ViewTrajectory_and_ShowTrajectory_always_enabled_when_populated()
    {
        var (vm, _, opA) = NewPopulatedVm();
        foreach (var s in States)
        {
            ReachState(vm, s);
            Assert.True(vm.ViewTrajectoryCommand.CanExecute(opA),  $"ViewTrajectory@{s}");
            Assert.True(vm.ShowTrajectoryCommand.CanExecute(null), $"ShowTrajectory@{s}");
        }
    }

    // --- 辅助 ---

    /// <summary>构造"满载"fixture：Operations 有 OpA(2步)且选中；RecordingOperation=OpB(1步)。</summary>
    private static (MainViewModel vm, ActionStep recStep, Operation opA) NewPopulatedVm()
    {
        var vm = new MainViewModel();
        var opA = new Operation { Name = "A" };
        opA.Steps.Add(new ActionStep(ActionType.LeftClick, 10, 20, MouseButton.Left, null, null, null, 0));
        opA.Steps.Add(new ActionStep(ActionType.LeftClick, 30, 40, MouseButton.Left, null, null, null, 0));
        vm.Operations.Add(opA);
        vm.SelectedOperation = opA;

        var opB = new Operation { Name = "rec" };
        var recStep = new ActionStep(ActionType.LeftClick, 1, 2, MouseButton.Left, null, null, null, 0);
        opB.Steps.Add(recStep);
        vm.RecordingOperation = opB;

        return (vm, recStep, opA);
    }

    private static bool CanExecute(MainViewModel vm, string cmd, ActionStep recStep) => cmd switch
    {
        "TogglePause"      => vm.TogglePauseCommand.CanExecute(null),
        "StopRecord"       => vm.StopRecordCommand.CanExecute(null),
        "ToggleRecord"     => vm.ToggleRecordCommand.CanExecute(null),
        "Play"             => vm.PlayCommand.CanExecute(null),
        "FinishEdit"       => vm.FinishEditCommand.CanExecute(null),
        "Clear"            => vm.ClearCommand.CanExecute(null),
        "DeleteRecordStep" => vm.DeleteRecordStepCommand.CanExecute(recStep),
        "Save"             => vm.SaveCommand.CanExecute(null),
        "Load"             => vm.LoadCommand.CanExecute(null),
        "DeleteOperation"  => vm.DeleteOperationCommand.CanExecute(null),
        _ => throw new ArgumentOutOfRangeException(nameof(cmd), cmd),
    };

    // 走合法路径置态（复用 Task 1 的护栏语义）。
    private static void ReachState(MainViewModel vm, AppState target)
    {
        if (vm.State != AppState.Idle) vm.State = AppState.Idle;
        switch (target)
        {
            case AppState.Idle: return;
            case AppState.Recording: vm.State = AppState.Recording; return;
            case AppState.Playing:   vm.State = AppState.Playing; return;
            case AppState.Editing:   vm.State = AppState.Recording; vm.State = AppState.Editing; return;
            case AppState.Paused:    vm.State = AppState.Recording; vm.State = AppState.Paused; return;
        }
    }
}
```

- [ ] **Step 2: 运行测试，确认失败**

运行：`dotnet test --filter "FullyQualifiedName~CanExecuteContractTests"`
预期：`Command_CanExecute_matches_contract` 中 **`DeleteOperation` × `Editing`** 一例 **FAIL**（当前 `CanDeleteOperation` 仅认 `Idle`，`Editing` 返回 false，而契约期望 true）。其余 49 例 PASS。

- [ ] **Step 3: 修复 `CanDeleteOperation`，与兄弟命令对齐**

`ViewModels/MainViewModel.cs:482`，将：
```csharp
    private bool CanDeleteOperation() => State == AppState.Idle && SelectedOperation is not null;
```
改为：
```csharp
    private bool CanDeleteOperation() => (State == AppState.Idle || State == AppState.Editing) && SelectedOperation is not null;
```

- [ ] **Step 4: 运行测试，确认通过**

运行：`dotnet test --filter "FullyQualifiedName~CanExecuteContractTests"`
预期：全部 PASS（含 `DeleteOperation × Editing = true`）。

- [ ] **Step 5: 运行全部测试，确认无回归**

运行：`dotnet test`
预期：全绿。

- [ ] **Step 6: 提交**

```bash
git add AutoMouse.Tests/CanExecuteContractTests.cs ViewModels/MainViewModel.cs
git commit -m "test(cmd): pin CanExecute contract matrix; fix DeleteOperation in Editing"
```

---

## Self-Review

**1. Spec 覆盖**
- 步骤 1（中央化状态机）→ Task 1（合法转移表 + `OnStateChanging` 护栏）。✓
- 步骤 2（CanExecute 回归表）→ Task 2（`Contract` 字典 + `[Theory]` 遍历）。✓
- 删除 bug 的"正确修法"→ Task 2 Step 3。✓

**2. 占位符扫描**：无 TBD/TODO；每步含完整代码与确切命令。

**3. 类型一致性**：`LegalStateTransitions` 元素类型 `(AppState, AppState)` 与 `OnStateChanging(AppState value)`、`_state` 一致；`Contract` 的 `bool[]` 长度 5 与 `States` 长度 5 一致；`ReachState` 在两个测试文件中实现一致（合法路径）。

**已知未覆盖（刻意留作后续，超出本次 1+2 范围）**：
- `SelectStep`/`EmergencyStop`/`MoveUpStep`/`MoveDownStep`/`DeleteStep`/`MoveUpRecord`/`MoveDownRecord`/`ChooseSaveFolder` 无 `CanExecute`（恒可用），未在矩阵中改为按态 gating——属独立决策，需另起计划。
- Overlay 与选中解耦（建议清单第 3 项）未在此涉及。
