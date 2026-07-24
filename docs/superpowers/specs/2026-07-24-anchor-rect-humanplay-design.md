# AutoMouse 锚点化重构设计（矩形目标 + 人手播放）

- 日期：2026-07-24
- 状态：已与用户确认，待撰写实现计划
- 关联：`docs/superpowers/specs/2026-07-23-automouse-design.md`（初版设计，本文为其重大演进）

## 1. 目标与动机

把 AutoMouse 从「录制整条移动轨迹 → 逐点瞬移回放」演进为：

- **只记离散锚点**：仅记录鼠标点击（左/右/中/双击）、滚轮滚动、拖拽；**纯鼠标移动不再记录**。点与点之间的移动路径由播放器自动生成。
- **锚点即矩形目标**：每个点击/滚轮落点是一个**矩形区域**（位置、大小均可记录后调整）。播放时在该矩形内**随机**取点点击，模拟「人手每次都点不准」。
- **最顶层半透明连线**：调整阶段用一个置顶透明 overlay 画出相邻目标之间的半透明直线，呈现「两点最短距离」，并支持直接拖拽编辑矩形。
- **人手曲线播放**：播放时鼠标不再按绝对直线移动，而是沿「连线管道」内随机撒点走一条带抖动的轨迹，模拟「人无法走出绝对直线」。

## 2. 总体数据流

```
录制(底层钩子) → RawEvent → EventAggregator(丢弃 Move,给每个锚点附默认矩形) → ActionStep[带矩形]
                                                                          ↓ 录制停止后自动进入
                                                              [调整阶段] OverlayWindow(置顶透明,可拖矩形+连线)
                                                                          ↓ 完成/保存
                                                                       Idle → F10 播放
                                                                          ↓
                MacroPlayer：上一落点 ──管道内随机航点──▶ 本步矩形内随机落点 → 执行(点/滚/拖)
```

## 3. 数据模型

`ActionStep` 增加可空字段（旧脚本无值时按「单点」处理，向后兼容）：

| 字段 | 含义 |
|---|---|
| `Width?` / `Height?` | 点击/滚轮目标的矩形宽高（`X`,`Y` 仍为左上角） |
| `DragEndWidth?` / `DragEndHeight?` | 拖拽终点矩形的宽高（`DragEndX`,`DragEndY` 仍为左上角） |

约定：
- 新录制时每个点击/滚轮落点自动附**默认矩形** `DefaultTargetSize = 24px`（绕落点居中），定义于 `RecordingThresholds` 或新增 `Defaults`。
- `ActionType.MouseMove` 枚举值保留（兼容旧脚本：播放时按「移动到目标、不点击」处理，同样走人手曲线），但**新录制不再产生**。
- 矩形宽高运行期钳到 `≥ 0`；`W=0/H=0` 即精确点（无扩散）。

## 4. 统一原语：矩形内随机取点

整个系统复用同一个原语：

- 点击落点 = 在目标矩形（轴对齐）内随机取点。
- 移动航点 = 把「两点连线」当成一个**沿方向摆放的管道矩形**，在内随机取点。

实现为一个纯函数（位于 `Core`，可被路径生成与落点选择共用）：

```
Point RandomInRect(Rectangle rect, Random rng)   // 轴对齐矩形内均匀随机
```

播放期使用单一 `Random.Shared` 实例；测试注入可种子化的 `Random` 以保证可复现。

## 5. 人手路径生成

`Core/HumanMousePath.cs`（新，纯函数）：

```
Point[] Generate(Point from, Point to, Random rng)
```

算法（**连线即管道，管道内随机，长轴单调推进，侧向每点独立随机**）：

1. `distance = |to - from|`；`distance < 1` 返回空数组（不移动）。
2. **管道矩形**：长轴 = `from→to` 方向，长度 = `distance`，宽度 `band = clamp(distance × 0.12, 4, 60)`（可调常量）。
3. 内部航点数 `N = clamp(round(distance / 8), 6, 60)`。
4. 对第 `i` 个内部航点（`i = 1..N`）：
   - **长轴位置**：单调推进 `t = i / (N+1)`，基准点 = `lerp(from, to, t)`。
   - **侧向偏移**：在 `[-band/2, +band/2]` 内**独立均匀随机**取 `o`，沿 `from→to` 的法线方向叠加到基准点。
5. 返回航点序列 `[from, …内部航点…, to]`；**首尾精确**（`to` 即落点，不漂移）。

说明：
- 采用**每点独立随机**（用户确认），呈明显抖动/手颤质感；若后续需要更顺滑，可加相邻平滑（当前不实现，YAGNI）。
- 注入 `Random` → 测试用种子复现。

## 6. 移动时长

`Core/MoveTiming.cs`（新，或并入 `PlaybackTiming`）：

```
int DurationMs(double distance, double speedMultiplier)
  = round( clamp(distance × 1.2, 80, 600) / max(speedMultiplier, ε) )
```

人手移动时长随距离增长、有上下限、受倍速调制。航点间延迟 = 总时长按 ease-in/out 分布到 `N+1` 段。

## 7. 执行器重构为低级原语

`IActionExecutor` 改为一组「dumb」原语，路径编排交给 `MacroPlayer`（便于单测，注入 Fake 执行器断言调用序列）：

```csharp
public interface IActionExecutor
{
    Point GetCursorPosition();          // GetCursorPos
    void MoveTo(int x, int y);          // 单次 SetCursorPos（一个航点）
    void SendButtonDown(MouseButton b); // SendInput down（假定光标已就位）
    void SendButtonUp(MouseButton b);   // SendInput up
    void SendWheel(int delta);          // SendInput wheel（假定光标已就位）
}
```

`Win32ActionExecutor` + `MouseController` 据此重构：`MoveTo` 即 `SetCursorPos`；`Send*` 即对应 `SendInput` 标志。`SetCursorPos/SendInput` 失败沿用现有 `Trace` 日志。

## 8. 播放器重构（`MacroPlayer`）

`MacroPlayer` 维护 `_lastPoint`（开播时取 `GetCursorPosition()`），并持有可注入的 `Random`（构造参数，默认 `Random.Shared`；测试传种子实例以确定性复现）。对每个 step：

1. 计算**落点**：
   - 点击/滚轮/双击/移动：目标矩形内 `RandomInRect`。
   - 拖拽：起点矩形内随机 + 终点矩形内随机。
   - 等待：无落点。
2. 若落点 ≠ `_lastPoint`：`HumanMousePath.Generate` 生成航点；总时长 = `MoveTiming.DurationMs`；逐航点 `MoveTo`，按 ease-in/out 分布的小延迟睡眠；**每航点间检查取消令牌**。
3. 组合执行：
   - `LeftClick/RightClick/MiddleClick` = `MoveTo(落点)` → `SendButtonDown` → `SendButtonUp`
   - `DoubleClick` = `MoveTo` → Down Up Down Up
   - `Drag` = `MoveTo(起点落点)` → `SendButtonDown(Left)` → 走管道到终点落点 → `SendButtonUp(Left)`
   - `Scroll` = `MoveTo(落点)` → `SendWheel(delta)`
   - `MouseMove`(旧) = 仅走管道移动，不点击
   - `Wait` = 仅延迟（沿用 `DelayBeforeMs`）
4. 更新 `_lastPoint` 为本次落点（拖拽为终点落点）。
5. **每次循环重新随机落点**（同一步在不同 loop 落点不同）。

## 9. Overlay 编辑层（B1：NCHITTEST 区域穿透）

`Overlay/OverlayWindow.xaml` + `.xaml.cs`（新）——置顶透明整屏窗口：

- 属性：`Topmost=True`、`AllowsTransparency=True`、`WindowStyle=None`、`Background=Transparent`、`ShowInTaskbar=False`、`ResizeMode=NoResize`。
- 覆盖虚拟屏（多显示器）：`Left=VirtualScreenLeft, Top=VirtualScreenTop, Width=VirtualScreenWidth, Height=VirtualScreenHeight`。
- **点击穿透**：`HwndSource.AddHook` 拦截 `WM_NCHITTEST (0x0084)`；命中矩形主体或角点手柄返回 `HTCLIENT`，否则返回 `HTTRANSPARENT (-1)`。→ 只有矩形/手柄可交互，其余区域点击直接穿透给桌面。
- **矩形可视化**：半透明填充 + 描边的 `Border` + 4 个角点手柄。
- **连线**：相邻目标矩形中心的半透明直线（呈现两点最短距离）；拖拽步额外画一条起点中心→终点中心的虚线。
- **拖拽编辑**：拖矩形主体改 `X/Y`；拖角点手柄改 `Width/Height`。直接改绑定的 `ActionStep` 矩形属性 → DataGrid 同步（单一数据源）。

`Overlay/OverlayHitTest.cs`（新，纯函数）：把「点命中矩形主体 / 命中哪个角点 / 未命中」抽为纯函数，可单测：

```
HitRegion HitTest(Rectangle rect, Point p, int handleSize)   // → None | Body | Corner(TL/TR/BL/BR)
```

## 10. 状态机（`AppState` + `MainViewModel`）

```
Idle ─[F9]→ Recording ─[F9 停]→ Editing(自动弹 overlay) ─[完成/保存]→ Idle
                                                                  └─[F10]→ Playing → Idle
```

- `AppState` 增加 `Editing`。
- 录到 0 步：跳过 Editing，回 Idle。
- Editing 中按 F10：先收 overlay 再播放。
- 新增 `完成编辑` 命令：隐藏 overlay、状态回 Idle（保留 Steps）。
- `保存` 命令在 Editing 中：先保存 `.json`、再隐藏 overlay、回 Idle。
- 两个命令都会隐藏 overlay；进入 Editing 时显示 overlay。

## 11. 错误处理

- overlay 创建失败（多屏/DPI 等）：`catch` → `Trace` 记录 → 回落到「仅 DataGrid 数字编辑」+ 状态栏提示。
- `SetCursorPos/SendInput` 失败：沿用现有 `Trace` 日志。
- 矩形宽高运行期钳到 `≥ 0`。
- `from ≈ to`：不生成航点，直接执行动作。
- 路径行走期间检查取消令牌；取消抛 `OperationCanceledException`，状态回 Idle。

## 12. 测试策略（xUnit）

- **EventAggregatorTests**（扩展）：不再产出 `MouseMove`；点击带默认矩形（24×24）；拖拽同时带起点与终点矩形。
- **HumanMousePathTests**（新）：种子复现；端点精确等于 `from`/`to`；内部点侧向偏移落在 `[-band/2, band/2]`；长轴单调推进；不同种子产出不同航点；`distance<1` 返回空。
- **MoveTimingTests**（新）：随距离增长、命中上下限、受倍速调制。
- **MacroPlayerTests**（重写，用 Fake 执行器记录原语调用序列）：
  - 点击落点在目标矩形内；
  - 拖拽 = `MoveTo(起点落点)` + `Down` + 中间航点 + `Up`，且 Up 位于终点矩形内；
  - 双击 = 2 次 Down/Up；
  - 同一步跨循环落点不同；
  - `MouseMove` 仅移动不点击；
  - 中途取消抛 `OperationCanceledException`。
- **ScriptRepositoryTests**（扩展）：新字段往返一致；旧格式（无矩形字段）加载兼容（按单点处理）。
- **OverlayHitTestTests**（新）：纯函数命中判定（主体/四角/未命中、含手柄尺寸边界）。

## 13. 文件清单

新增：
- `Core/HumanMousePath.cs`
- `Core/MoveTiming.cs`
- `Core/RandomInRect.cs`（或并入 HumanMousePath）
- `Overlay/OverlayWindow.xaml` + `Overlay/OverlayWindow.xaml.cs`
- `Overlay/OverlayHitTest.cs`
- 对应测试文件。

修改：
- `Core/ActionStep.cs`（+Width/Height/DragEndWidth/DragEndHeight）
- `Core/EventAggregator.cs`（丢弃 MouseMove；附默认矩形）
- `Core/RecordingThresholds.cs`（+ DefaultTargetSize）
- `Core/IActionExecutor.cs`（原语化）
- `Core/MacroPlayer.cs`（路径编排 + 随机落点 + lastPoint）
- `Win32/MouseController.cs`、`Win32/Win32ActionExecutor.cs`（实现原语）
- `ViewModels/AppState.cs`（+ Editing）
- `ViewModels/MainViewModel.cs`（Editing 状态、overlay 显隐、完成命令）
- `MainWindow.xaml`（工具栏：完成编辑按钮、状态提示）
- `Persistence/ScriptRepository.cs`（新字段随 `System.Text.Json` 自动序列化）

## 14. 范围与非目标（YAGNI）

- 不做高斯/中心加权落点分布（默认均匀随机）。
- 不做航点侧向平滑（默认每点独立随机）。
- 不做 overlay 常驻显示（仅调整阶段弹出）。
- 不做贝塞尔曲线（已被「连线管道随机」取代）。
- 不做多套曲线算法切换。
