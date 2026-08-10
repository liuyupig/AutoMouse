# 录制暂停/继续 · 按钮合并 · 删除 bug 修复 实现计划

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** 让录制支持真正的暂停/继续、录制页两行按钮合一行（主按钮三态 + 停止）、播放页播放/停止合一，并修复「删除操作」被全屏 overlay 遮挡的 bug。

**Architecture:** `InputRecorder` 增加不卸载 hook 的暂停标志；`AppState` 增 `Paused`；`MainViewModel` 拆分录制命令（开始/暂停/停止）、热键按状态分派、选中节点不再自动弹 overlay、删除操作先关 overlay；XAML 用 `DataTrigger` 按状态切换按钮文字与命令。

**Tech Stack:** WPF + WPF UI (lepo) · CommunityToolkit.Mvvm (`[RelayCommand]`/`[ObservableProperty]`) · xUnit · net10.0-windows

## Global Constraints

- **不动**：`Overlay/OverlayWindow.*`、`Core/MacroPlayer.cs`、`Core/ScriptRepository.cs`、`Core/ActionStep.cs`、`ViewModels/Operation.cs`、`Core/HotkeyService.cs`（键位 F9/F10/F12 不变，仅 VM 侧 `OnHotkey` 分派语义改变）。
- 现有所有单元测试保持通过。
- 命名/文案遵循 spec：主按钮三态「● 录制 (F9) / ⏸ 暂停 (F9) / ▶ 继续 (F9)」；停止「■ 停止」；播放/停止「▶ 播放 (F10) / ■ 停止 (F10)」。
- 测试框架 xUnit，全局 `using Xunit` 已在 `AutoMouse.Tests.csproj`；测试可直接 `new MainViewModel()`（构造不装 hook、不弹 UI）。

## File Structure

- **Modify** `Core/InputRecorder.cs` — 增 `IsPaused`/`Pause()`/`Resume()`，hook 回调与 `Start`/`Stop` 配合。
- **Modify** `ViewModels/AppState.cs` — 枚举加 `Paused`。
- **Modify** `ViewModels/MainViewModel.cs` — 录制命令拆分、`OnHotkey` 分派、`SelectStep` 去 overlay、`DeleteOperation` 关 overlay、新增 `ShowTrajectoryCommand`、`RefreshCommands` 通知新命令。
- **Modify** `MainWindow.xaml` — 录制页两行合一 + 三态主按钮 + 停止按钮；播放页播放/停止合一 + 删独立紧急停止 + 属性面板加「显示轨迹」；Resources 加两个按钮 Style。
- **Create** `AutoMouse.Tests/InputRecorderPauseTests.cs`
- **Create** `AutoMouse.Tests/MainViewModelRecordCommandTests.cs`
- **Create** `AutoMouse.Tests/SelectStepOverlayTests.cs`

---

### Task 1: InputRecorder 暂停能力

**Files:**
- Modify: `Core/InputRecorder.cs`
- Test: `AutoMouse.Tests/InputRecorderPauseTests.cs`

**Interfaces:**
- Produces: `InputRecorder.IsPaused` (`bool`, public getter)、`Pause()`、`Resume()`（不依赖 hook 安装，可独立调用）。

- [ ] **Step 1: 写失败测试**

Create `AutoMouse.Tests/InputRecorderPauseTests.cs`:
```csharp
using AutoMouse.Core;

namespace AutoMouse.Tests;

public class InputRecorderPauseTests
{
    [Fact]
    public void IsPaused_Defaults_False() => Assert.False(new InputRecorder().IsPaused);

    [Fact]
    public void Pause_Sets_IsPaused_True()
    {
        var r = new InputRecorder();
        r.Pause();
        Assert.True(r.IsPaused);
    }

    [Fact]
    public void Resume_Clears_IsPaused()
    {
        var r = new InputRecorder();
        r.Pause();
        r.Resume();
        Assert.False(r.IsPaused);
    }
}
```

- [ ] **Step 2: 运行测试，确认失败**

Run: `dotnet test AutoMouse.Tests/AutoMouse.Tests.csproj --filter "FullyQualifiedName~InputRecorderPauseTests"`
Expected: 编译失败（`IsPaused`/`Pause`/`Resume` 未定义）。

- [ ] **Step 3: 实现**

在 `Core/InputRecorder.cs` 中：

(a) 在 `public bool IsRecording => _hook != IntPtr.Zero;` 这一行的下方，新增：
```csharp
    /// <summary>True while capture is paused (hook still installed, events dropped). Set via Pause/Resume.</summary>
    public bool IsPaused { get; private set; }

    /// <summary>Pause capture without uninstalling the hook: incoming mouse events are dropped until Resume.</summary>
    public void Pause() => IsPaused = true;

    /// <summary>Resume capture after a Pause.</summary>
    public void Resume() => IsPaused = false;
```

(b) `Start()` 方法体第一行（`if (IsRecording) return;` 之后、`while (_events.TryDequeue...)` 之前）加：
```csharp
        IsPaused = false;
```

(c) `Stop()` 方法体第一行（`if (!IsRecording) return;` 之前）加：
```csharp
        IsPaused = false;
```

(d) `HookCallback` 方法，把当前第一行 `if (nCode >= 0)` 整块改为先判暂停：
```csharp
    private IntPtr HookCallback(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode >= 0 && !IsPaused)
        {
            var info = Marshal.PtrToStructure<MSLLHOOKSTRUCT>(lParam);
            var (type, scroll) = MouseMessageTranslator.Translate(wParam.ToInt32(), info.mouseData);
            if (type.HasValue && type.Value != RawEventType.MouseMove)
                _events.Enqueue(new RawEvent(type.Value, info.pt.X, info.pt.Y, scroll, info.time));
        }
        return NativeMethods.CallNextHookEx(_hook, nCode, wParam, lParam);
    }
```

- [ ] **Step 4: 运行测试，确认通过**

Run: `dotnet test AutoMouse.Tests/AutoMouse.Tests.csproj --filter "FullyQualifiedName~InputRecorderPauseTests"`
Expected: 3 passed。

- [ ] **Step 5: 提交**

```bash
git add Core/InputRecorder.cs AutoMouse.Tests/InputRecorderPauseTests.cs
git commit -m "feat(recorder): add pause/resume without uninstalling hook"
```

---

### Task 2: AppState +Paused 与录制命令重构

**Files:**
- Modify: `ViewModels/AppState.cs`
- Modify: `ViewModels/MainViewModel.cs`（`ToggleRecord`/新增 `TogglePause`/`StopRecord`/`OnHotkey` RecordToggle/`RefreshCommands`）
- Test: `AutoMouse.Tests/MainViewModelRecordCommandTests.cs`

**Interfaces:**
- Consumes: Task 1 的 `_recorder.Pause()`/`Resume()`。
- Produces: `MainViewModel.TogglePauseCommand`、`MainViewModel.StopRecordCommand`（均 `[RelayCommand]` 生成）；`AppState.Paused`。

- [ ] **Step 1: 写失败测试**

Create `AutoMouse.Tests/MainViewModelRecordCommandTests.cs`:
```csharp
using AutoMouse.Core;
using AutoMouse.ViewModels;

namespace AutoMouse.Tests;

public class MainViewModelRecordCommandTests
{
    private static MainViewModel NewVm() => new();

    [Fact]
    public void TogglePause_Recording_To_Paused_And_Back()
    {
        var vm = NewVm();
        vm.State = AppState.Recording;

        Assert.True(vm.TogglePauseCommand.CanExecute(null));
        vm.TogglePauseCommand.Execute(null);
        Assert.Equal(AppState.Paused, vm.State);

        vm.TogglePauseCommand.Execute(null);
        Assert.Equal(AppState.Recording, vm.State);
    }

    [Fact]
    public void TogglePause_Cannot_Execute_When_Idle()
    {
        var vm = NewVm();
        vm.State = AppState.Idle;
        Assert.False(vm.TogglePauseCommand.CanExecute(null));
    }

    [Fact]
    public void Stop_From_Paused_Goes_Idle()
    {
        var vm = NewVm();
        vm.State = AppState.Paused;

        Assert.True(vm.StopRecordCommand.CanExecute(null));
        vm.StopRecordCommand.Execute(null);
        Assert.Equal(AppState.Idle, vm.State);
    }

    [Fact]
    public void Stop_Cannot_Execute_When_Idle()
    {
        var vm = NewVm();
        vm.State = AppState.Idle;
        Assert.False(vm.StopRecordCommand.CanExecute(null));
    }
}
```

- [ ] **Step 2: 运行测试，确认失败**

Run: `dotnet test AutoMouse.Tests/AutoMouse.Tests.csproj --filter "FullyQualifiedName~MainViewModelRecordCommandTests"`
Expected: 编译失败（`AppState.Paused` 未定义、`TogglePauseCommand`/`StopRecordCommand` 不存在）。

- [ ] **Step 3: 实现 — AppState**

`ViewModels/AppState.cs` 改为：
```csharp
namespace AutoMouse.ViewModels;

public enum AppState { Idle, Recording, Paused, Playing, Editing }
```

- [ ] **Step 4: 实现 — MainViewModel 录制命令**

在 `ViewModels/MainViewModel.cs` 中：

(a) 替换现有 `ToggleRecord` / `CanRecord`（约 106-112 行）为：
```csharp
    [RelayCommand(CanExecute = nameof(CanRecord))]
    private void ToggleRecord()
    {
        if (State == AppState.Idle) StartRecord();
    }
    private bool CanRecord() => State == AppState.Idle;
```

(b) 紧接其上（`ToggleRecord` 之前）新增暂停与停止命令：
```csharp
    [RelayCommand(CanExecute = nameof(CanPause))]
    private void TogglePause()
    {
        if (State == AppState.Recording)
        {
            _recorder.Pause();
            State = AppState.Paused;
            Status = "已暂停录制（再按继续 / F9）";
        }
        else if (State == AppState.Paused)
        {
            _recorder.Resume();
            State = AppState.Recording;
            Status = "录制中…（再按暂停 / F9）";
        }
    }
    private bool CanPause() => State == AppState.Recording || State == AppState.Paused;

    [RelayCommand(CanExecute = nameof(CanStopRecord))]
    private void StopRecording()
    {
        if (State == AppState.Paused) _recorder.Resume(); // ensure final snapshot flushes
        StopRecord();
    }
    private bool CanStopRecord() => State == AppState.Recording || State == AppState.Paused;
```

(c) `OnHotkey` 的 `RecordToggle` 分支（约 57 行），把：
```csharp
            case HotkeyAction.RecordToggle: ToggleRecordCommand.Execute(null); break;
```
改为：
```csharp
            case HotkeyAction.RecordToggle:
                if (State == AppState.Idle) ToggleRecordCommand.Execute(null);
                else TogglePauseCommand.Execute(null);
                break;
```

(d) `RefreshCommands`（约 511 行）在 `ToggleRecordCommand.NotifyCanExecuteChanged();` 之后加两行：
```csharp
        TogglePauseCommand.NotifyCanExecuteChanged();
        StopRecordCommand.NotifyCanExecuteChanged();
```

- [ ] **Step 5: 运行测试，确认通过**

Run: `dotnet test AutoMouse.Tests/AutoMouse.Tests.csproj --filter "FullyQualifiedName~MainViewModelRecordCommandTests"`
Expected: 4 passed。

- [ ] **Step 6: 提交**

```bash
git add ViewModels/AppState.cs ViewModels/MainViewModel.cs AutoMouse.Tests/MainViewModelRecordCommandTests.cs
git commit -m "feat(record): split start/pause/stop commands and add Paused state"
```

---

### Task 3: 播放/停止热键分派 + 删除 bug 治标治本

**Files:**
- Modify: `ViewModels/MainViewModel.cs`（`OnHotkey` Play 分派、`SelectStep`、`DeleteOperation`、新增 `ShowTrajectoryCommand`、`RefreshCommands`）
- Test: `AutoMouse.Tests/SelectStepOverlayTests.cs`

**Interfaces:**
- Produces: `MainViewModel.ShowTrajectoryCommand`；`SelectStep` 不再调 `ShowOverlay`（回归 `2026-07-27-play-button-reorg` spec 原意）。

- [ ] **Step 1: 写失败测试**

Create `AutoMouse.Tests/SelectStepOverlayTests.cs`:
```csharp
using AutoMouse.Core;
using AutoMouse.ViewModels;

namespace AutoMouse.Tests;

public class SelectStepOverlayTests
{
    [Fact]
    public void SelectStep_Sets_Selection_Without_Popping_Overlay()
    {
        // Regression guard: previously SelectStep called ShowOverlay() -> new OverlayWindow(),
        // which throws off a UI thread. Selecting a node must NOT auto-open the overlay.
        var vm = new MainViewModel();
        var op = new Operation { Name = "op" };
        var step = new ActionStep(ActionType.LeftClick, 10, 20, MouseButton.Left, null, null, null, 0);
        op.Steps.Add(step);
        vm.Operations.Add(op);

        vm.SelectStepCommand.Execute(step);

        Assert.Same(op, vm.SelectedOperation);
        Assert.Same(step, vm.SelectedStep);
    }
}
```

- [ ] **Step 2: 运行测试，确认失败**

Run: `dotnet test AutoMouse.Tests/AutoMouse.Tests.csproj --filter "FullyQualifiedName~SelectStepOverlayTests"`
Expected: FAIL（`SelectStep` 内 `ShowOverlay()` → `new OverlayWindow()` 在测试线程抛异常）。

- [ ] **Step 3: 实现 — SelectStep 去 overlay**

替换 `SelectStep`（约 84-104 行）为：
```csharp
    /// <summary>Select a step from the flat play list and set its owning Operation. Does NOT pop the
    /// overlay — trajectory view is opt-in via ShowTrajectoryCommand (avoids full-screen occlusion).</summary>
    [RelayCommand]
    private void SelectStep(ActionStep? step)
    {
        if (step is null) return;
        Operation? owner = null;
        foreach (var op in Operations)
        {
            bool found = false;
            for (int i = 0; i < op.Steps.Count; i++)
                if (ReferenceEquals(op.Steps[i], step)) { found = true; break; }
            if (found) { owner = op; break; }
        }
        if (owner is null) return;
        SelectedOperation = owner;
        SelectedStep = step;
    }
```

- [ ] **Step 4: 实现 — ShowTrajectoryCommand**

在 `ViewTrajectoryCommand`（约 447-455 行）之后新增：
```csharp
    /// <summary>Explicitly open the overlay for the currently selected operation/step (Play-page property panel).</summary>
    [RelayCommand(CanExecute = nameof(CanShowTrajectory))]
    private void ShowTrajectory()
    {
        var op = SelectedOperation;
        if (op is null) return;
        if (ShowOverlay() && _overlay is not null)
        {
            _overlay.HighlightStep = SelectedStep;
            _overlay.SetTrajectory(PlaybackPath.Generate(op.Steps, _pathRng));
        }
    }
    private bool CanShowTrajectory() => SelectedOperation is not null && SelectedOperation.Steps.Count > 0;
```

- [ ] **Step 5: 实现 — DeleteOperation 关 overlay（治标）**

`DeleteOperation`（约 429 行）方法体，把第一行 `var op = SelectedOperation;` 之前加：
```csharp
        HideOverlay(); // hide full-screen trajectory so the confirm box is visible and no stale path remains
```
（即方法开头先 `HideOverlay();`，再 `var op = SelectedOperation; if (op is null) return;`。）

- [ ] **Step 6: 实现 — OnHotkey Play 分派**

`OnHotkey` 的 `Play` 分支（约 58 行），把：
```csharp
            case HotkeyAction.Play: PlayCommand.Execute(null); break;
```
改为：
```csharp
            case HotkeyAction.Play:
                if (State == AppState.Playing) EmergencyStopCommand.Execute(null);
                else PlayCommand.Execute(null);
                break;
```

- [ ] **Step 7: 实现 — RefreshCommands 通知 ShowTrajectory**

`RefreshCommands` 末尾（`ViewTrajectoryCommand.NotifyCanExecuteChanged();` 之后）加：
```csharp
        ShowTrajectoryCommand.NotifyCanExecuteChanged();
```

- [ ] **Step 8: 运行测试，确认通过**

Run: `dotnet test AutoMouse.Tests/AutoMouse.Tests.csproj --filter "FullyQualifiedName~SelectStepOverlayTests"`
Expected: 1 passed。

- [ ] **Step 9: 全量回归（确认未破坏现有测试）**

Run: `dotnet test AutoMouse.sln`
Expected: 全绿（原有 + 新增）。

- [ ] **Step 10: 提交**

```bash
git add ViewModels/MainViewModel.cs AutoMouse.Tests/SelectStepOverlayTests.cs
git commit -m "fix(play): stop auto-opening overlay on node select; hide overlay before delete; add ShowTrajectory"
```

---

### Task 4: 录制页 XAML — 两行合一 + 三态主按钮 + 停止

**Files:**
- Modify: `MainWindow.xaml`（Resources 加 `RecordToggleButtonStyle`；录制页 224-232 行两行合并为一行）

- [ ] **Step 1: 加三态按钮 Style**

在 `<ui:FluentWindow.Resources>` 内、`ToolbarButton` Style 之后（约 33 行后）新增：
```xml
        <Style x:Key="RecordToggleButtonStyle" TargetType="ui:Button" BasedOn="{StaticResource ToolbarButton}">
            <Setter Property="Appearance" Value="Primary"/>
            <Setter Property="Content" Value="● 录制 (F9)"/>
            <Setter Property="Command" Value="{Binding ToggleRecordCommand}"/>
            <Style.Triggers>
                <DataTrigger Binding="{Binding State}" Value="{x:Static vm:AppState.Recording}">
                    <Setter Property="Content" Value="⏸ 暂停 (F9)"/>
                    <Setter Property="Command" Value="{Binding TogglePauseCommand}"/>
                </DataTrigger>
                <DataTrigger Binding="{Binding State}" Value="{x:Static vm:AppState.Paused}">
                    <Setter Property="Content" Value="▶ 继续 (F9)"/>
                    <Setter Property="Command" Value="{Binding TogglePauseCommand}"/>
                </DataTrigger>
            </Style.Triggers>
        </Style>
```

- [ ] **Step 2: 合并录制页两行按钮**

把录制页里的两个 `StackPanel`（当前 224-232 行）整体替换为单个：
```xml
                    <StackPanel Orientation="Horizontal" DockPanel.Dock="Top" Margin="0,0,0,12">
                        <ui:Button Style="{StaticResource RecordToggleButtonStyle}"/>
                        <ui:Button Style="{StaticResource ToolbarButton}" Appearance="Danger" Content="■ 停止"
                                   Command="{Binding StopRecordCommand}"/>
                        <ui:Button Style="{StaticResource ToolbarButton}" Appearance="Secondary" Content="清空"
                                   Command="{Binding ClearCommand}"/>
                        <ui:Button Style="{StaticResource ToolbarButton}" Appearance="Secondary" Content="删除节点"
                                   Command="{Binding DeleteRecordStepCommand}"/>
                        <ui:Button Style="{StaticResource ToolbarButton}" Appearance="Secondary" Content="保存…"
                                   Command="{Binding SaveCommand}" Margin="20,0,0,0"/>
                    </StackPanel>
```

- [ ] **Step 3: 构建验证**

Run: `dotnet build AutoMouse.sln`
Expected: 构建成功，无 XAML 解析错误。

- [ ] **Step 4: 提交**

```bash
git add MainWindow.xaml
git commit -m "feat(ui): merge record toolbar to one row with pause-toggle button"
```

---

### Task 5: 播放页 XAML — 播放/停止合一 + 删紧急停止 + 显示轨迹

**Files:**
- Modify: `MainWindow.xaml`（Resources 加 `PlayStopButtonStyle`；播放页顶部按钮行；属性面板加「显示轨迹」）

- [ ] **Step 1: 加播放/停止按钮 Style**

在 `<ui:FluentWindow.Resources>` 内、`RecordToggleButtonStyle` 之后新增：
```xml
        <Style x:Key="PlayStopButtonStyle" TargetType="ui:Button" BasedOn="{StaticResource ToolbarButton}">
            <Setter Property="Appearance" Value="Primary"/>
            <Setter Property="Content" Value="▶ 播放 (F10)"/>
            <Setter Property="Command" Value="{Binding PlayCommand}"/>
            <Style.Triggers>
                <DataTrigger Binding="{Binding State}" Value="{x:Static vm:AppState.Playing}">
                    <Setter Property="Appearance" Value="Danger"/>
                    <Setter Property="Content" Value="■ 停止 (F10)"/>
                    <Setter Property="Command" Value="{Binding EmergencyStopCommand}"/>
                </DataTrigger>
            </Style.Triggers>
        </Style>
```

- [ ] **Step 2: 播放页顶部按钮行 — 合并播放/停止、删独立紧急停止**

把播放页顶部第一个 `StackPanel`（当前约 279-285 行，含 加载/播放/紧急停止/删除操作/保存位置）替换为：
```xml
                        <StackPanel Orientation="Horizontal" Margin="0,0,0,10">
                            <ui:Button Style="{StaticResource ToolbarButton}" Appearance="Secondary" Content="加载…" Command="{Binding LoadCommand}"/>
                            <ui:Button Style="{StaticResource PlayStopButtonStyle}"/>
                            <ui:Button Style="{StaticResource ToolbarButton}" Appearance="Danger" Content="🗑 删除操作" Command="{Binding DeleteOperationCommand}" Margin="20,0,0,0"/>
                            <ui:Button Style="{StaticResource ToolbarButton}" Appearance="Secondary" Content="📁 保存位置" Command="{Binding ChooseSaveFolderCommand}"/>
                        </StackPanel>
```

- [ ] **Step 3: 属性面板加「显示轨迹」按钮**

在右侧属性面板 `ScrollViewer` 内（当前约 351-355 行），把：
```xml
                                        <StackPanel>
                                            <TextBlock Text="节点属性" FontWeight="SemiBold" Margin="0,0,0,12"/>
                                            <ContentControl Content="{Binding SelectedStep}"
                                                            ContentTemplate="{StaticResource StepPropsTemplate}"/>
                                        </StackPanel>
```
替换为：
```xml
                                        <StackPanel>
                                            <TextBlock Text="节点属性" FontWeight="SemiBold" Margin="0,0,0,8"/>
                                            <ui:Button Style="{StaticResource ToolbarButton}" Appearance="Secondary"
                                                       Content="📍 显示轨迹" Command="{Binding ShowTrajectoryCommand}"
                                                       Margin="0,0,0,12"/>
                                            <ContentControl Content="{Binding SelectedStep}"
                                                            ContentTemplate="{StaticResource StepPropsTemplate}"/>
                                        </StackPanel>
```

- [ ] **Step 4: 构建验证**

Run: `dotnet build AutoMouse.sln`
Expected: 构建成功。

- [ ] **Step 5: 提交**

```bash
git add MainWindow.xaml
git commit -m "feat(ui): merge play/stop into one button; add show-trajectory; remove standalone emergency-stop button"
```

---

### Task 6: 全量构建、测试与手动验收

**Files:** 无（验证步骤）

- [ ] **Step 1: 全量构建**

Run: `dotnet build AutoMouse.sln`
Expected: 成功，0 error。

- [ ] **Step 2: 全量测试**

Run: `dotnet test AutoMouse.sln`
Expected: 全绿（含原有 87 + 新增 8）。

- [ ] **Step 3: 运行应用并按清单手动验收**

Run: `dotnet run --project AutoMouse.csproj`（或用户现有启动方式）。逐条核对：

- 录制页工具栏为**一行**：`[● 录制 (F9)] [■ 停止] [清空] [删除节点] [保存…]`。
- 点「录制」→ 进入录制态，主按钮变「⏸ 暂停 (F9)」；点暂停 → 暂停期间点击**不入队**（节点数不增）；主按钮变「▶ 继续」；点继续 → 恢复捕获。
- 录制中/暂停中「■ 停止」可点 → 结束录制、进入 Editing、步骤出现在播放页。
- F9 行为与主按钮一致（Idle 录制 / Recording 暂停 / Paused 继续）。
- 播放页顶部只见**一个**按钮：Idle 显示「▶ 播放 (F10)」、Playing 显示「■ 停止 (F10)」；F10 随状态切换。独立「紧急停止」按钮已删除；F12 仍可紧急停止。
- 播放页**点节点行**：仅高亮 + 右侧属性，**不再弹全屏 overlay**。点 🎬 操作卡片头部仍弹出轨迹预览。
- 属性面板「📍 显示轨迹」→ 弹出 overlay 并高亮选中节点（Esc 关闭）。
- 选中某操作后点「🗑 删除操作」→ **确认对话框可见**（无遮挡）→ 确认后操作移除、自动选中下一个、overlay 关闭、无残影。

- [ ] **Step 4: 收尾提交（如有手动微调）**

仅当验收中发现并修复了小问题时执行：
```bash
git add -A
git commit -m "fix(ui): verification adjustments from manual acceptance"
```

---

## Self-Review 结论

- **Spec 覆盖**：spec §1→Task1；§2→Task2 Step3；§3（录制命令/F9）→Task2、（播放 F10）→Task3 Step6、（SelectStep/DeleteOperation/ShowTrajectory）→Task3；§4 录制页→Task4；§5 播放页→Task5；验收标准→Task6。无遗漏。
- **占位符**：无 TBD/TODO，每步含完整代码或精确命令。
- **类型一致性**：`TogglePauseCommand`、`StopRecordCommand`、`ShowTrajectoryCommand`、`AppState.Paused`、`IsPaused`/`Pause()`/`Resume()` 在定义与使用处一致。
- **风险点**：`MainViewModelRecordCommandTests` 通过直接设 `vm.State` 模拟录制态（绕过装 hook 的 `StartRecord`）；`Stop_From_Paused` 依赖 `StopRecord()` 在 `RecordingOperation == null` 时回落 `Idle`（现状即如此）。`DeleteOperation` 含 `MessageBox.Show`，不单测，靠 Task6 手动验收。
