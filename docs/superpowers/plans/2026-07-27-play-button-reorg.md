# 播放/录制页按钮重组 实现计划（子项目 A）

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** 录制页精简为「清空/保存」;加等待/删除选中/上移/下移移到播放页属性面板;播放页新增「删除操作」;点节点不再自动弹 overlay,改由「显示轨迹」按钮显式触发。

**Architecture:** 复用现有 `AddWait/DeleteSelected/MoveUp/MoveDown` 命令(它们的 `CanExecute` 在播放页选中节点后即满足)。仅新增两个 ViewModel 命令:`DeleteOperationCommand`(带 MessageBox 确认)、`ShowTrajectoryCommand`(显式弹 overlay)。`SelectStep` 去掉自动 `ShowOverlay`。

**Tech Stack:** WPF (.NET 10)、WPF-UI、CommunityToolkit.Mvvm (`[RelayCommand]`/`[ObservableProperty]`)。

## Global Constraints

- **代码改动不 git commit**（用户约定「改但不提交」，最后统一 review）。计划中无 commit 步骤。
- 仅改 `MainWindow.xaml` 与 `ViewModels/MainViewModel.cs`;**不动** Overlay/录制器/持久化/数据模型。
- 测试策略：`MainViewModel` 命令依赖 WPF(`MessageBox`/`OverlayWindow`)，与项目现有测试范围（仅 Core）一致，**不为 UI 命令新增单测**。每个任务用 `dotnet build`(0 错误) + `dotnet test`(现有 87 测试不回归) + 手动视觉验收。
- `MessageBox`/`SaveFileDialog` 等已在 `using System.Windows;` / `using Microsoft.Win32;`（`MainViewModel.cs:5,11`），无需新增 using。
- 新按钮沿用 `Style="{StaticResource ToolbarButton}"`（`MainWindow.xaml:30-33`）。

## File Structure

- Modify: `ViewModels/MainViewModel.cs`
  - `SelectStep`（`:78-93`）—— 去掉 `:90-92` 的 `ShowOverlay()` + `HighlightStep`。
  - 新增 `DeleteOperation`/`ShowTrajectory` 命令（插入到 `Load` 后、`IsIdle` 前，约 `:339` 与 `:341` 之间）。
  - `RefreshCommands`（`:348-360`）—— 追加两条 `NotifyCanExecuteChanged`。
- Modify: `MainWindow.xaml`
  - 录制页第 2 行工具栏（`:220-227`）—— 移除 4 个节点级按钮。
  - 播放页顶部第 1 行（`:257-261`）—— 加「删除操作」。
  - 播放页属性面板（`:324-330`）—— 标题下加节点级工具条;占位提示文字（`:333`）更新。
- 不创建新文件。

---

### Task 1: ViewModel — SelectStep 去 overlay + 新增 DeleteOperation/ShowTrajectory

**Files:**
- Modify: `ViewModels/MainViewModel.cs:78-93`（SelectStep）、`:339-341`（新增命令）、`:348-360`（RefreshCommands）

**Interfaces:**
- Consumes: `ShowOverlay()`（`:144-161`）、`_overlay.HighlightStep`、`Operations`、`SelectedOperation`/`SelectedStep`、`AppState.Idle`。
- Produces: `DeleteOperationCommand`、`ShowTrajectoryCommand`（供 Task 3 的 XAML 绑定）。

- [ ] **Step 1: `SelectStep` 去掉自动弹 overlay**

把 `MainViewModel.cs:89-93` 的：
```csharp
        SelectedStep = step;
        // Reuse the post-record full-screen overlay to show this step's real trajectory.
        ShowOverlay();
        if (_overlay is not null) _overlay.HighlightStep = step;
    }
```
改为：
```csharp
        SelectedStep = step;
    }
```

- [ ] **Step 2: 新增 `DeleteOperation` 与 `ShowTrajectory` 命令**

把 `MainViewModel.cs:338-341` 的：
```csharp
        Status = $"已加载操作「{op.Name}」（{op.Steps.Count} 步）";
    }

    private bool IsIdle() => State == AppState.Idle && SelectedOperation is not null;
```
改为：
```csharp
        Status = $"已加载操作「{op.Name}」（{op.Steps.Count} 步）";
    }

    [RelayCommand(CanExecute = nameof(CanDeleteOperation))]
    private void DeleteOperation()
    {
        var op = SelectedOperation;
        if (op is null) return;
        var result = MessageBox.Show($"确定删除操作「{op.Name}」？", "确认删除",
            MessageBoxButton.OKCancel, MessageBoxImage.Warning);
        if (result != MessageBoxResult.OK) return;
        int index = Operations.IndexOf(op);
        Operations.Remove(op);
        SelectedOperation = Operations.Count == 0
            ? null
            : index < Operations.Count ? Operations[index] : Operations[^1];
        Status = $"已删除操作「{op.Name}」";
    }
    private bool CanDeleteOperation() => State == AppState.Idle && SelectedOperation is not null;

    /// <summary>显式弹出全屏轨迹 overlay 并高亮选中节点（点击节点不再自动弹出）。</summary>
    [RelayCommand(CanExecute = nameof(CanShowTrajectory))]
    private void ShowTrajectory()
    {
        if (SelectedStep is null) return;
        if (ShowOverlay() && _overlay is not null)
            _overlay.HighlightStep = SelectedStep;
    }
    private bool CanShowTrajectory() => SelectedStep is not null;

    private bool IsIdle() => State == AppState.Idle && SelectedOperation is not null;
```

- [ ] **Step 3: `RefreshCommands` 通知两个新命令**

把 `MainViewModel.cs:348-360` 的：
```csharp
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
        FinishEditCommand.NotifyCanExecuteChanged();
    }
```
改为（末尾追加两行）：
```csharp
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
        FinishEditCommand.NotifyCanExecuteChanged();
        DeleteOperationCommand.NotifyCanExecuteChanged();
        ShowTrajectoryCommand.NotifyCanExecuteChanged();
    }
```

- [ ] **Step 4: 构建验证**

Run: `dotnet build`
Expected: BUILD SUCCEEDED，0 错误（确认 `[RelayCommand]` 源生成器生成了 `DeleteOperationCommand`/`ShowTrajectoryCommand`）。

- [ ] **Step 5: 回归测试**

Run: `dotnet test --nologo`
Expected: 失败 0，通过 87。

---

### Task 2: 录制页工具栏精简（移除 4 个节点级按钮）

**Files:**
- Modify: `MainWindow.xaml:220-227`

- [ ] **Step 1: 移除加等待/删除选中/上移/下移**

把 `MainWindow.xaml:220-227` 的：
```xml
                    <StackPanel Orientation="Horizontal" DockPanel.Dock="Top" Margin="0,0,0,12">
                        <ui:Button Style="{StaticResource ToolbarButton}" Appearance="Secondary" Content="清空" Command="{Binding ClearCommand}"/>
                        <ui:Button Style="{StaticResource ToolbarButton}" Appearance="Secondary" Content="加等待" Command="{Binding AddWaitCommand}"/>
                        <ui:Button Style="{StaticResource ToolbarButton}" Appearance="Secondary" Content="删除选中" Command="{Binding DeleteSelectedCommand}"/>
                        <ui:Button Style="{StaticResource ToolbarButton}" Appearance="Secondary" Content="↑ 上移" Command="{Binding MoveUpCommand}"/>
                        <ui:Button Style="{StaticResource ToolbarButton}" Appearance="Secondary" Content="↓ 下移" Command="{Binding MoveDownCommand}"/>
                        <ui:Button Style="{StaticResource ToolbarButton}" Appearance="Secondary" Content="保存…" Command="{Binding SaveCommand}" Margin="20,0,0,0"/>
                    </StackPanel>
```
改为：
```xml
                    <StackPanel Orientation="Horizontal" DockPanel.Dock="Top" Margin="0,0,0,12">
                        <ui:Button Style="{StaticResource ToolbarButton}" Appearance="Secondary" Content="清空" Command="{Binding ClearCommand}"/>
                        <ui:Button Style="{StaticResource ToolbarButton}" Appearance="Secondary" Content="保存…" Command="{Binding SaveCommand}" Margin="20,0,0,0"/>
                    </StackPanel>
```

- [ ] **Step 2: 构建验证**

Run: `dotnet build`
Expected: BUILD SUCCEEDED。

- [ ] **Step 3: 手动验收**

运行应用，切「● 录制」页：工具栏只见「清空」「保存」(+ 操作下拉/录制/完成编辑)。加等待/删除选中/上移/下移消失。

---

### Task 3: 播放页 UI 接线（顶部删除操作 + 属性面板节点级工具条 + 提示更新）

**Files:**
- Modify: `MainWindow.xaml:257-261`（顶部加删除操作）、`:324-330`（属性面板工具条）、`:333`（占位提示）

**Interfaces:**
- Consumes: Task 1 产出的 `DeleteOperationCommand`、`ShowTrajectoryCommand`；现有 `AddWait/DeleteSelected/MoveUp/MoveDown` 命令。

- [ ] **Step 1: 顶部工具栏加「删除操作」**

把 `MainWindow.xaml:257-261` 的：
```xml
                        <StackPanel Orientation="Horizontal" Margin="0,0,0,10">
                            <ui:Button Style="{StaticResource ToolbarButton}" Appearance="Secondary" Content="加载…" Command="{Binding LoadCommand}"/>
                            <ui:Button Style="{StaticResource ToolbarButton}" Appearance="Primary" Content="▶ 播放 (F10)" Command="{Binding PlayCommand}"/>
                            <ui:Button Style="{StaticResource ToolbarButton}" Appearance="Danger" Content="■ 紧急停止 (F12)" Command="{Binding EmergencyStopCommand}"/>
                        </StackPanel>
```
改为：
```xml
                        <StackPanel Orientation="Horizontal" Margin="0,0,0,10">
                            <ui:Button Style="{StaticResource ToolbarButton}" Appearance="Secondary" Content="加载…" Command="{Binding LoadCommand}"/>
                            <ui:Button Style="{StaticResource ToolbarButton}" Appearance="Primary" Content="▶ 播放 (F10)" Command="{Binding PlayCommand}"/>
                            <ui:Button Style="{StaticResource ToolbarButton}" Appearance="Danger" Content="■ 紧急停止 (F12)" Command="{Binding EmergencyStopCommand}"/>
                            <ui:Button Style="{StaticResource ToolbarButton}" Appearance="Danger" Content="🗑 删除操作" Command="{Binding DeleteOperationCommand}" Margin="20,0,0,0"/>
                        </StackPanel>
```

- [ ] **Step 2: 属性面板顶部加节点级工具条**

把 `MainWindow.xaml:324-330` 的：
```xml
                                    <ScrollViewer VerticalScrollBarVisibility="Auto" Margin="16,14">
                                        <StackPanel>
                                            <TextBlock Text="节点属性" FontWeight="SemiBold" Margin="0,0,0,12"/>
                                            <ContentControl Content="{Binding SelectedStep}"
                                                            ContentTemplate="{StaticResource StepPropsTemplate}"/>
                                        </StackPanel>
                                    </ScrollViewer>
```
改为：
```xml
                                    <ScrollViewer VerticalScrollBarVisibility="Auto" Margin="16,14">
                                        <StackPanel>
                                            <TextBlock Text="节点属性" FontWeight="SemiBold" Margin="0,0,0,12"/>
                                            <!-- 节点级操作（作用于选中节点） -->
                                            <StackPanel Orientation="Horizontal" Margin="0,0,0,12">
                                                <ui:Button Style="{StaticResource ToolbarButton}" Appearance="Secondary" Content="加等待" Command="{Binding AddWaitCommand}"/>
                                                <ui:Button Style="{StaticResource ToolbarButton}" Appearance="Secondary" Content="删除选中" Command="{Binding DeleteSelectedCommand}"/>
                                                <ui:Button Style="{StaticResource ToolbarButton}" Appearance="Secondary" Content="↑ 上移" Command="{Binding MoveUpCommand}"/>
                                                <ui:Button Style="{StaticResource ToolbarButton}" Appearance="Secondary" Content="↓ 下移" Command="{Binding MoveDownCommand}"/>
                                                <ui:Button Style="{StaticResource ToolbarButton}" Appearance="Secondary" Content="📍 显示轨迹" Command="{Binding ShowTrajectoryCommand}" Margin="12,0,0,0"/>
                                            </StackPanel>
                                            <ContentControl Content="{Binding SelectedStep}"
                                                            ContentTemplate="{StaticResource StepPropsTemplate}"/>
                                        </StackPanel>
                                    </ScrollViewer>
```

- [ ] **Step 3: 更新占位提示文字（不再自动弹轨迹）**

把 `MainWindow.xaml:333` 的：
```xml
                                               Text="← 点击左侧节点查看属性&#x0a;并全屏显示它的真实轨迹(按 Esc 关闭)">
```
改为：
```xml
                                               Text="← 点击左侧节点选中并查看属性&#x0a;点「显示轨迹」可全屏查看真实路径(按 Esc 关闭)">
```

- [ ] **Step 4: 构建验证**

Run: `dotnet build`
Expected: BUILD SUCCEEDED。

- [ ] **Step 5: 回归测试**

Run: `dotnet test --nologo`
Expected: 失败 0，通过 87。

- [ ] **Step 6: 手动验收（完整流程）**

运行应用，切「▶ 播放」页，加载/录制若干操作。核对：
1. 顶部出现「🗑 删除操作」；选中某 🎬 后点它→弹确认框→确认后该 Operation 移除并自动选中下一个（列表空则无选中）。
2. 右侧属性面板顶部出现「加等待/删除选中/↑上移/↓下移/📍显示轨迹」。
3. **点击左侧节点不再弹全屏 overlay**，仅高亮 + 显示属性面板。
4. 选中节点后，四按钮可用：加等待追加一步、删除选中移除该步、上/下移交换顺序。
5. 点「📍 显示轨迹」→ 弹全屏 overlay 并高亮该节点（Esc 关闭）。
6. 录制页仍能正常录制→编辑→保存。

---

## Self-Review

**1. Spec 覆盖：**
- 录制页只留清空/保存 → Task 2 ✓
- 加等待/删除选中/上移/下移移到播放页 → Task 3 Step 2 ✓
- 播放页新增删除操作（确认对话框、删后选同索引/末项/清空）→ Task 1 Step 2 + Task 3 Step 1 ✓
- 点节点不自动弹 overlay + 显示轨迹按钮 → Task 1 Step 1 + Task 3 Step 2 ✓
- 不动 Overlay/录制器/持久化 → Global Constraints ✓
- 现有 87 测试不回归 → 每 Task 的 test 步骤 ✓

**2. Placeholder scan：** 无 TBD/TODO；每个代码步含完整可粘贴代码；命令含预期 build/test 输出。✓

**3. 类型/名称一致性：** `DeleteOperationCommand`/`ShowTrajectoryCommand`（CommunityToolkit 源生成：方法名 `DeleteOperation`→`DeleteOperationCommand`）、`CanDeleteOperation`/`CanShowTrajectory`、`MessageBox`/`MessageBoxButton`/`MessageBoxResult`（`System.Windows`）、`Operations[^1]`（C# 索引）在 Task 1 与 Task 3 绑定间一致。✓
