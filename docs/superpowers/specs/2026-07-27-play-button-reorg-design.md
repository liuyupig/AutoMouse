# 播放/录制页按钮重组 设计（子项目 A）

- 日期: 2026-07-27
- 系列: A→B→C 三子项目中的 **A**（按钮重组）。B=历史持久化、C=录制实时轨迹，各自独立 spec。
- 范围: 录制页与播放页的工具栏按钮布局、播放页新增「删除操作」、点节点交互调整
- 关联文件: `MainWindow.xaml`、`ViewModels/MainViewModel.cs`

## 背景

- **录制页**工具栏(`MainWindow.xaml:209-251`)第 2 行有: 清空/加等待/删除选中/上移/下移/保存。其中加等待/删除选中/上移/下移是**节点级**操作，更适合放在负责多操作管理的播放页。
- **播放页**(`MainWindow.xaml:254-350`)顶部只有: 加载/播放/紧急停止/循环/倍速;右侧是节点属性面板。缺少操作级(🎬)的删除能力。
- **点节点会自动弹全屏 overlay**(`SelectStep` 在 `MainViewModel.cs:91-92` 调 `ShowOverlay` + 设 `HighlightStep`)。若把节点级按钮放右侧属性面板,全屏 overlay 会遮住按钮导致点不到。

## 目标

1. 录制页只保留「清空」「保存」;加等待/删除选中/上移/下移移到播放页。
2. 播放页新增「删除操作」(删选中的 🎬 Operation)。
3. 调整点节点行为: 不再自动弹 overlay,改由「显示轨迹」按钮显式触发——使节点级按钮可用。
4. 「录制完直接编辑或保存」现状已满足(Editing 态可拖拽编辑、可 Save),本子项目不额外改动。

## 设计

### 1. 录制页精简
- 工具栏第 2 行**移除**: 加等待、删除选中、上移、下移。
- **保留**: 清空、保存(第 1 行操作下拉/录制(F9)/完成编辑、DataGrid 不变)。

### 2. 播放页顶部加「删除操作」(操作级)
- 倍速后加 `🗑 删除操作` 按钮 → 新增 `DeleteOperationCommand`,作用于 `SelectedOperation`。
- 行为: 弹 `MessageBox` 确认(OKCancel, Warning 图标)→ 从 `Operations` 移除;删后若列表非空则选中同索引(越界则末项),否则 `SelectedOperation = null`。
- `CanExecute` (`CanDeleteOperation`): `SelectedOperation != null && State == Idle`。

### 3. 播放页右侧属性面板加节点级按钮(节点级)
- 属性面板顶部加工具条: `[加等待][删除选中][↑上移][↓下移]` + `[📍 显示轨迹]`。
- 前四个绑定**现有**命令 `AddWaitCommand`/`DeleteSelectedCommand`/`MoveUpCommand`/`MoveDownCommand`,作用于 `SelectedStep`。这些命令的 `CanExecute`(`HasSelection`/`IsIdle`)在播放页选中节点后(State 仍为 Idle、`SelectedStep` 非空)即满足,**无需改动**。
- `[显示轨迹]` → 新增 `ShowTrajectoryCommand`: 调 `ShowOverlay()` 成功后设 `_overlay.HighlightStep = SelectedStep`。`CanExecute` (`CanShowTrajectory`): `SelectedStep != null`。

### 4. 播放页点节点不再自动弹 overlay
- `SelectStep`(`MainViewModel.cs:78-93`)**去掉** `ShowOverlay()` 与 `_overlay.HighlightStep = step` 两行,只保留「定位所属 Operation → 设 `SelectedOperation` → 设 `SelectedStep`」。高亮与属性面板照常工作。
- 查看轨迹改为显式: 选中节点后点 `[显示轨迹]`(Esc 关闭,现状不变)。

### 5. 作用范围
- 改 `MainWindow.xaml`: 录制页第 2 行精简;播放页顶部加删除操作按钮;属性面板顶部加节点级工具条。
- 改 `MainViewModel.cs`: `SelectStep` 去 overlay;新增 `DeleteOperationCommand`、`ShowTrajectoryCommand` 及其 `CanExecute`;在 `RefreshCommands` 中通知这两个新命令。
- **不动**: Overlay 渲染、`InputRecorder`、`ScriptRepository`、`ActionStep`/`Operation` 数据模型(B/C 才动)。

## 验收标准

- 录制页工具栏只见「清空」「保存」(+ 操作下拉/录制/完成编辑);加等待/删除选中/上移/下移消失。
- 播放页顶部「删除操作」: 选中某 🎬 后点它→弹确认→确认后该 Operation 从列表移除,自动选中下一个(或清空)。
- 播放页右侧属性面板顶部出现节点级四按钮 + 显示轨迹;选中一个节点后,四按钮可用并对该节点生效(加等待追加、删除选中移除、上/下移交换)。
- 点击节点:**不再**弹出全屏 overlay,仅高亮 + 显示属性。
- 点「显示轨迹」→ 弹出全屏 overlay 并高亮该节点(Esc 关闭)。
- 录制页的录制→编辑→保存流程不受影响。
- 现有 87 个单元测试保持通过。
