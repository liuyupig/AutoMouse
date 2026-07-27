# 录制时实时真实轨迹 设计（子项目 C）

- 日期: 2026-07-27
- 系列: A→B→C 三子项目中的 **C**（录制实时轨迹）。A=按钮重组、B=历史持久化(均已完成)。
- 范围: 录制时全屏 overlay 实时绘制真实鼠标移动轨迹
- 关联文件: `Core/InputRecorder.cs`、`Overlay/OverlayWindow.xaml.cs`、`ViewModels/MainViewModel.cs`、`MainWindow.xaml.cs`

## 背景

录制器在两层**故意丢弃 MouseMove**: `InputRecorder.HookCallback`(`:78` filter)与 `EventAggregator.Aggregate`(`:40` 无 case)。`OverlayWindow.Redraw`(`:97-192`)只画锚点矩形 + 锚点中心连线 + 节点点,**不会画折线、无实时通道**。`StartRecord`(`MainViewModel.cs:100-116`)不显示 overlay。用户要录制时实时看到真实鼠标路径。

## 目标

1. 录制时全屏 overlay **实时**绘制真实鼠标移动轨迹(一条 Polyline)。
2. 轨迹与已录制锚点(点击/滚动/拖拽)**同屏共存**。
3. 停止录制即清空轨迹,进入锚点编辑态(现状)。
4. **不持久化** —— 轨迹不写进脚本 json(脚本体积不变);播放页「显示轨迹」仍是锚点中心连线。

## 设计

### 1. 轨迹捕获(`InputRecorder.cs`)
- 新增独立 `ConcurrentQueue<RawEvent> _trace`(`:13` 旁,与 `_events` 并列)。
- 新增 `event Action<IReadOnlyList<RawEvent>>? TraceUpdated`(`:19` 旁)。
- `HookCallback`(`:77-78`): MouseMove 分流入 `_trace`,**仍不入 `_events`** → `EventAggregator.Aggregate` 完全不变,step 聚合零污染。
- 100ms 循环(`:55-63`): 新增 `PublishTrace()` —— drain `_trace.ToArray()` → 清空 → `_syncCtx.Post` 触发 `TraceUpdated`(10Hz,每批含这 100ms 内全部点,轨迹连续)。
- `Stop`(`:43-53`): 最终 `PublishSnapshot()` 后清空 `_trace`,防止泄漏进编辑态。

### 2. 轨迹渲染(`OverlayWindow.xaml.cs`)
- 新增 `private Polyline? _liveTrace;`(`:32` 旁)。
- 新增 `public void SetLiveTrace(IReadOnlyList<(int X, int Y)> pts)`: 空 → 隐藏 `_liveTrace`;非空 → 物理 px→DIP(`DipX/DipY`,`:89-93`)映射后写入 `Polyline.Points`。**绕过 `Redraw()`**(per-frame 成本恒定,不论点数)。
- 首次调用时惰性创建 `Polyline` 并 `Surface.Children.Insert(0, _liveTrace)`(底层,锚点在上)。
- 样式: `Stroke=#CC26C6DA`(半透明青绿)、`StrokeThickness=1.5`、`StrokeLineJoin=Round`、`StrokeStartLineCap/EndLineCap=Round`。

### 3. 生命周期(`MainViewModel.cs` + `MainWindow.xaml.cs`)
- `StartRecord`(`:100-116`): `ShowOverlay()` + `Bind(steps, RefreshEditedStep)`(锚点随录制出现) + 订阅 `_recorder.TraceUpdated`(转 `_overlay.SetLiveTrace`)。
- 新增 `OnTraceUpdated(IReadOnlyList<RawEvent> pts)` handler: 若 `_overlay` 可见则 `SetLiveTrace(pts)`。
- `StopRecord`(`:118-138`): 转编辑态前 `_overlay?.SetLiveTrace(空)` 清轨迹;现有 `ShowOverlay` 重新 `Bind` 接管锚点编辑。
- **Esc 录制时不关 overlay**: `MainWindow.OnPreviewKeyDown`(`:32-36`)增加判断 —— 仅 `State != Recording` 时 Esc 调 `HideTrajectoryOverlay()`;录制靠 F9 停止。

### 4. 不持久化
- 轨迹仅当次录制会话可见,停止即清,**不写入** `MacroScript`/脚本 json。
- 播放页「显示轨迹」(A 子项目)仍是锚点中心连线(不变)。

### 5. 作用范围
- 改: `Core/InputRecorder.cs`、`Overlay/OverlayWindow.xaml.cs`、`ViewModels/MainViewModel.cs`、`MainWindow.xaml.cs`(Esc)。
- **不动**: `EventAggregator`、`ScriptRepository`/脚本格式、录制页/播放页布局、节点 UI。

## 实现要点(精确接入点)

| 关注点 | 位置 | 动作 |
|---|---|---|
| trace 队列 | `InputRecorder.cs:13` | 加 `_trace` ConcurrentQueue |
| trace 事件 | `InputRecorder.cs:19` | 加 `TraceUpdated` 事件 |
| 分流 MouseMove | `InputRecorder.cs:77-78` | MouseMove 入 `_trace`,`_events` 过滤不变 |
| 轮询发送 | `InputRecorder.cs:55-63` | 加 `PublishTrace()`(100ms 循环) |
| 停止清空 | `InputRecorder.cs:43-53` | final snapshot 后清 `_trace` |
| Polyline + setter | `OverlayWindow.xaml.cs:32` | 加 `_liveTrace` + `SetLiveTrace`(绕过 Redraw) |
| 录制显示 overlay | `MainViewModel.cs:100-116` | StartRecord 中 ShowOverlay+Bind+订阅 |
| 转发 trace | `MainViewModel.cs`(新 handler) | `OnTraceUpdated` → `SetLiveTrace` |
| 停止清轨迹 | `MainViewModel.cs:118-138` | StopRecord 中 `SetLiveTrace(空)` |
| Esc 录制时不关 | `MainWindow.xaml.cs:32-36` | 仅非 Recording 时关 |

## 验收标准

- 开始录制(F9)→ 全屏 overlay 出现,移动鼠标可见**实时青绿折线**跟随真实路径。
- 录制中点击 → 锚点(矩形/节点)与轨迹**同屏共存**;轨迹持续延伸。
- 停止录制(F9) → 轨迹消失,进入锚点编辑态(现状不变)。
- 录制中按 Esc → overlay **不关闭**;F9 正常停止。
- 保存脚本 → json **不含**轨迹点(体积与无此功能时一致);重新加载播放,「显示轨迹」仍为锚点中心连线。
- 现有 94 个单元测试保持通过。
