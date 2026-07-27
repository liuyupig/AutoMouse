# 播放页节点时间线改造设计

- 日期: 2026-07-27
- 范围: 播放页(▶ 播放) 左侧节点列表的视觉与交互
- 关联文件: `MainWindow.xaml`(`FlatStepRowTemplate`)、`Converters/ReferenceEqualsConverter.cs`

## 背景

播放页左侧用 `FlatStepRowTemplate`(`MainWindow.xaml:41-78`) 渲染每个 `Operation` 内的 `ActionStep`，当前是堆叠的卡片行,存在两个问题:

1. **节点之间没有连线** — 无法体现执行顺序/流程。
2. **点击节点无持久选中高亮** — `StepRow_Click` → `SelectStepCommand` 会设置 `SelectedStep` 并弹出轨迹/显示属性,但模板的视觉触发器只有 `IsMouseOver`,鼠标移开即消失。

## 目标

把左侧 step 列表改造为垂直时间线:

- 节点用**圆点**表示,圆点之间用**竖线**连接。
- 选中节点(`step == SelectedStep`)用**蓝色圆环**包裹,并补上持久的选中高亮。
- 保留节点旁的类型/坐标/详情文字(完整时间线节点,已与用户确认)。

## 设计

### 1. 时间线单元(替换 `FlatStepRowTemplate`)

每个 step 渲染为一个两列 `Grid`:

- **左列(固定 ~28px,「轨道」)**: 上方一段竖线 + 一个圆点。
- **右列**: 类型(SemiBold) + (X,Y) + 详情,文字沿用现状。

**连线归属**: 竖线「进入」每个节点(画在圆点上方),组内第一个 step(`AlternationIndex==0`)不画竖线 → 天然无需判断末尾项,避开 WPF 里末尾项难处理的痛点。

### 2. 圆点 + 蓝色圆环

- **圆点**: `Ellipse`,默认 `SystemAccentColorLight1`。
- **选中态**(`step == SelectedStep`,复用 `ReferenceEqualsConverter` + `RelativeSource` 找窗口 `SelectedStep`,写法同 `MainWindow.xaml:224-232`): 圆点外叠加一个更大半径、透明填充、`#2F7DF6` 描边的**圆环**;整行背景用半透明强调色(`#2F7DF6` 约 12% 不透明度)轻微高亮。

### 3. 禁用节点(选择性播放)

`IsEnabled=false` 的 step(运行时勾选「启用播放」控制,见 `StepPropsTemplate`): 圆点变灰、连线变虚线,一眼可辨哪些会被跳过。

### 4. 跨 Operation 不连线

`Operation`(🎬)卡片之间保持现状断开(各自独立时间线),仅 Operation 内部连线;Operation 选中边框(`#2F7DF6`)不变。

## 实现要点

- 仅改 `MainWindow.xaml`: 重写 `FlatStepRowTemplate`;Operation 内 `Steps` 的 `ItemsControl` 加 `AlternationCount`,用 `AlternationIndex==0` 的 DataTrigger 隐藏首项上方竖线。
- 选中态圆环用 `DataTrigger` + `ReferenceEqualsConverter`(已存在于 `Converters/ReferenceEqualsConverter.cs`,页内已注册为 `RefEqConverter`)。
- **不改** ViewModel 逻辑、Overlay、录制页、数据模型(`ActionStep`/`Operation`)。

## 验收标准

- step 列表呈垂直时间线: 圆点 + 竖线 + 完整文字(类型/坐标/详情)。
- 点击某 step: 该圆点显示蓝色圆环且**持续**高亮(非仅 hover);再次点击其他 step 圆环随之移动。
- Operation 内首节点无上方竖线;跨 Operation 不连线。
- `IsEnabled=false` 的 step: 圆点灰、连线虚线。
- 录制页、Overlay、属性面板行为不受影响。
