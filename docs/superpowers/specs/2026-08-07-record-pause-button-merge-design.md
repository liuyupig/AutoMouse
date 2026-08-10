# 录制暂停/继续 · 按钮合并 · 删除 bug 修复 设计

- 日期: 2026-08-07
- 范围: 录制页「录制/暂停/继续」三态切换 + 两行按钮合并成一行；播放页「播放/停止」合一；修复播放页「删除操作」按钮被全屏 overlay 遮挡的 bug
- 关联文件: `Core/InputRecorder.cs`、`ViewModels/AppState.cs`、`ViewModels/MainViewModel.cs`、`MainWindow.xaml`
- 关联历史: `2026-07-27-play-button-reorg-design.md`（其「点节点不再自动弹 overlay、改显式显示轨迹」一节在当前代码中未落地，本 spec 补齐）

## 背景

- 录制页工具栏现为**两行**：第 1 行只有「● 录制 (F9)」，第 2 行是「清空 / 删除节点 / 保存…」。`ToggleRecordCommand` 内部已是开始↔停止切换，但按钮文字固定，且无真正的「暂停-继续」。
- 底层 `InputRecorder` 只有 `Start()/Stop()`，**无暂停能力**——录制中无法临时停capture。
- 播放页顶部「▶ 播放」与「■ 紧急停止」是两个独立按钮/命令。
- **删除操作 bug**：播放页选中操作（`OperationCard_Click`→`ViewTrajectory`）或点节点（`SelectStep`）都会弹 `Topmost="True"`、覆盖虚拟屏的全屏 overlay。点「🗑 删除操作」时，`MessageBox.Show` 的确认框**非置顶**，被 overlay 遮住→用户看不到确认框，感觉「点了没反应」；删除后 overlay 仍绑着被删操作的轨迹→残影。

## 目标

1. 录制支持**真正的暂停/继续**（暂停期间停止捕获、不卸载 hook，继续后接着录）。
2. 录制页两行按钮**合并成一行**，主按钮按状态三态切换「录制 / 暂停 / 继续」，并新增独立「■ 停止」结束录制。
3. 播放页「播放」与「停止」**合并成一个**切换按钮；删除独立的「紧急停止」按钮（F12 全局紧急停止热键保留）。
4. 修复删除操作 bug，治标 + 治本：
   - 治标：`DeleteOperation` 先 `HideOverlay()`，确认框可见、删除后无残影。
   - 治本：点节点/操作**不再自动弹全屏 overlay**，改由属性面板「📍 显示轨迹」显式触发。

## 设计

### 1. 录制器暂停能力 — `Core/InputRecorder.cs`
- 新增 `public bool IsPaused { get; private set; }`。
- 新增 `Pause()`：`IsPaused = true`（**不卸载 hook**，hook 仍安装、聚合循环仍跑，只是不再产出新事件）。
- 新增 `Resume()`：`IsPaused = false`。
- `HookCallback` 在 `IsPaused` 为 true 时**跳过 `_events.Enqueue`**（仍 `CallNextHookEx`，不影响系统）。
- `Start()`：开头 `IsPaused = false`（重置）。
- `Stop()`：开头先 `IsPaused = false` 再走原流程（保证最终快照 `PublishSnapshot` 正常）。

### 2. 状态机 — `ViewModels/AppState.cs`
- `enum AppState { Idle, Recording, Paused, Playing, Editing }`（新增 `Paused`）。
- 状态流：`Idle →(录制)→ Recording →(暂停)→ Paused →(继续)→ Recording →(停止)→ Editing/Idle`。

### 3. 命令与热键 — `ViewModels/MainViewModel.cs`

**重构录制命令**（现为单一 `ToggleRecord`）：
- `ToggleRecordCommand`（`CanRecord`）：仅 `State == Idle` 时 `StartRecord()`。**去掉**原 `Recording→StopRecord` 分支。
- 新 `TogglePauseCommand`（`CanPause`：`State == Recording || State == Paused`）：
  - `Recording` → `_recorder.Pause()`，`State = Paused`，`Status = "已暂停录制（再按继续）"`。
  - `Paused` → `_recorder.Resume()`，`State = Recording`，`Status = "录制中…（再按暂停）"`。
- 新 `StopRecordCommand`（`CanStopRecord`：`State == Recording || State == Paused`）：`if (State==Paused) _recorder.Resume();` 再调现有 `StopRecord()`（进入 Editing/Idle，发布到 Operations、弹编辑 overlay）。

**热键 F9**（`OnHotkey` 的 `RecordToggle` 分支）：按 `State` 分派——
- `Idle` → `ToggleRecordCommand`
- `Recording`/`Paused` → `TogglePauseCommand`
（F9 不再直接停止；结束录制用「■ 停止」按钮或 F12 紧急停止。）

**播放/停止合一**（`OnHotkey` 的 `Play` 分支）：按 `State` 分派——
- `Playing` → `EmergencyStopCommand`
- 其他 → `PlayCommand`

**删除 bug 修复**：
- `SelectStep`：**去掉** `ShowOverlay()` 与 `_overlay.HighlightStep/SetTrajectory`，仅定位所属 Operation、设 `SelectedOperation` 与 `SelectedStep`。
- `ViewTrajectoryCommand`（点 🎬 操作卡片头部）：**保留**弹 overlay 预览轨迹（这是用户显式查看动作，不变）。
- `DeleteOperation`：方法体开头加 `HideOverlay()`（MessageBox 前），保证确认框可见、删除后无残影。
- 新 `ShowTrajectoryCommand`（`CanShowTrajectory`：`SelectedOperation != null && Steps.Count > 0`）：`ShowOverlay()` 成功后设 `_overlay.HighlightStep = SelectedStep`、`SetTrajectory(PlaybackPath.Generate(op.Steps, _pathRng))`。供属性面板「显示轨迹」按钮调用。

**`RefreshCommands`** 增加 `TogglePauseCommand`、`StopRecordCommand`、`ShowTrajectoryCommand` 的 `NotifyCanExecuteChanged()`；`OnStateChanged` 已触发 `RefreshCommands` 覆盖三态切换。

> 节点级编辑命令（清空/删除节点/保存等）的 `CanExecute` 仍限定 `Idle/Editing`，**Paused 态不开放**编辑（暂停仅临时停 capture，编辑需先「停止」进入 Editing）。保持最小改动，不在本 spec 扩展。

### 4. 录制页 XAML — 两行合并为一行 — `MainWindow.xaml`
合并为单个 `StackPanel Orientation="Horizontal"`：
`[主按钮] [■ 停止] [清空] [删除节点] [保存…]`

- **主按钮**：`Appearance="Primary"`，用 `Style` + 按 `State` 的 `DataTrigger` 切换 `Content` 与 `Command`：
  - `Idle` →「● 录制 (F9)」+ `ToggleRecordCommand`
  - `Recording` →「⏸ 暂停 (F9)」+ `TogglePauseCommand`
  - `Paused` →「▶ 继续 (F9)」+ `TogglePauseCommand`
- **停止按钮**：`Appearance="Danger"` Content「■ 停止」+ `StopRecordCommand`。
- 其余清空/删除节点/保存：沿用现命令与 `ToolbarButton` 样式。

### 5. 播放页 XAML — 播放/停止合一 + 显示轨迹 — `MainWindow.xaml`
- 顶部工具栏：删除独立「■ 紧急停止」按钮；原「▶ 播放」按钮改为按 `State` 的 `DataTrigger` 切换：
  - `Idle`/`Editing` →「▶ 播放 (F10)」+ `PlayCommand`（`Primary`）
  - `Playing` →「■ 停止 (F10)」+ `EmergencyStopCommand`（`Danger`）
- 右侧属性面板顶部（「节点属性」标题下）加一行：`[📍 显示轨迹]` → `ShowTrajectoryCommand`。

### 6. 作用范围
- 改：`Core/InputRecorder.cs`、`ViewModels/AppState.cs`、`ViewModels/MainViewModel.cs`、`MainWindow.xaml`。
- 不动：`Overlay/OverlayWindow.*`（渲染逻辑不变）、`Core/MacroPlayer.cs`、`Core/ScriptRepository.cs`、`ActionStep`/`Operation` 数据模型、`HotkeyService`（键位不变，仅 VM 侧分派语义改变）。
- `MainWindow.xaml.cs`：无需改（`OnHotkey` 在 VM；`OperationCard_Click`/`StepRow_Click` 路由不变）。

## 验收标准

- 录制页工具栏为**一行**：主按钮 + 停止 + 清空 + 删除节点 + 保存。
- 录制三态：Idle 按「录制」/F9 → 开始捕获；Recording 主按钮变「暂停」、按之/F9 → 暂停（期间点击不入队）；Paused 主按钮变「继续」、按之/F9 → 继续捕获；任意录制态按「■ 停止」→ 结束、进入 Editing、步骤发布到播放页。
- 播放页顶部只见**一个**播放/停止按钮：Idle/Editing 显示「播放」、Playing 显示「停止」；F10 随状态切换播放/停止。独立的紧急停止按钮消失，F12 仍可全局紧急停止。
- 播放页**点节点行**：仅高亮 + 显示属性，**不再**弹全屏 overlay；点 🎬 操作卡片头部仍弹轨迹预览；属性面板「显示轨迹」可显式弹出 overlay 并高亮选中节点（Esc 关闭）。
- 「删除操作」：选中操作后点删除→**确认框可见**（无遮挡）→确认后该 Operation 移除、自动选中下一个（或清空）、overlay 关闭无残影。
- 新增/现有单元测试全部通过（InputRecorder 暂停、ViewModel 命令状态转换、SelectStep 不弹 overlay）。
