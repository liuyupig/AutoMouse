# AutoMouse — 设计文档

- **日期**：2026-07-23
- **状态**：已通过设计评审，待实现
- **目标平台**：Windows，.NET 10，WPF

## 1. 目标与范围

做一个 Windows 桌面鼠标自动化工具，核心是「**录入一系列鼠标操作 → 回放这一系列操作**」。

**v1 范围**：

- GUI 桌面窗口（WPF）。
- 两种录入方式：**实时录制**（全局钩子捕获真实鼠标动作并保留时间间隔）+ **手动编辑**（界面增删改步骤）。
- 支持的动作：鼠标移动、左/右/中键单击、双击、拖拽、滚轮、等待。
- 回放：循环次数（N 或无限）、倍速、随时停止。
- 全局热键控制录制/播放/紧急停止。
- 脚本以 JSON 保存/加载。

**v1 明确不做**：

- 键盘输入（后续版本再加）。
- 条件步骤（等待颜色/图像/窗口出现）。
- 脚本编辑器内的可视化编辑器（坐标拾取等），仅用 DataGrid。
- 跨平台（仅 Windows）。

## 2. 架构分层

依赖单向向下。上层依赖下层接口，下层不引用上层。

| 层 | 职责 | 依赖 |
|---|---|---|
| **UI**（WPF / MVVM） | `MainWindow` + `MainViewModel`，编排下面三层，显示步骤列表与状态 | Core、Persistence |
| **Core**（领域逻辑） | 操作步骤模型、脚本、录制器、播放器、热键服务 | Win32 |
| **Win32**（互操作） | P/Invoke 封装：全局钩子、`SendInput`、热键、光标 | 无 |
| **Persistence** | JSON 读写脚本 | Core（数据模型） |

设计原则：**Core 层不直接依赖 UI**，且把「纯逻辑」（步骤聚合、延迟/倍速计算、JSON 往返）与「Win32 调用」分离，使纯逻辑可单元测试。

## 3. 数据模型

### 3.1 `ActionStep`

一条不可变操作步骤（C# `record`）。字段：

| 字段 | 类型 | 说明 |
|---|---|---|
| `Type` | `ActionType` | 动作类型（见下） |
| `X`, `Y` | `int` | 目标坐标，虚拟屏绝对像素 |
| `Button` | `MouseButton?` | Left/Right/Middle（点击/拖拽类用） |
| `ScrollDelta` | `int?` | 滚轮增量（一个 notch = 120） |
| `DragEndX`, `DragEndY` | `int?` | 拖拽终点坐标（拖拽类用） |
| `DelayBeforeMs` | `int` | 执行本步前的等待毫秒（录制时由相邻事件时间戳算出，可手动改） |

### 3.2 `ActionType`（枚举）

`MouseMove`、`LeftClick`、`RightClick`、`MiddleClick`、`DoubleClick`、`Drag`、`Scroll`、`Wait`。

> `Wait` = 纯等待，坐标字段无意义，仅 `DelayBeforeMs` 有效（手动新增时用）。

### 3.3 `MacroScript`

- `Name`：脚本名。
- `Steps`：`IList<ActionStep>`，有序。
- `LoopCount`：循环次数，`0` 表示无限。默认 `1`。
- `SpeedMultiplier`：回放倍速，`>0`。默认 `1.0`（`SpeedMultiplier` 除以 `DelayBeforeMs` 得到实际等待）。

## 4. Win32 互操作（`Win32/`）

集中所有 P/Invoke，封装为静态类 `NativeMethods`，含结构体与常量。涉及：

- **全局鼠标钩子**：`SetWindowsHookEx(WH_MOUSE_LL)` / `UnhookWindowsHookEx` / `CallNextHookEx`，回调读 `MSLLHOOKSTRUCT`（含 `pt` 坐标、`mouseData`、`time`）。
- **回放**：`SendInput`，配合 `MOUSEINPUT`。绝对定位使用 `MOUSEEVENTF_ABSOLUTE | MOUSEEVENTF_MOVE`，并加 `MOUSEEVENTF_VIRTUALDESK` 以多显示器归一化：`absX = (x * 65535) / virtualWidth`，`absY = (y * 65535) / virtualHeight`，虚拟屏尺寸取自 `GetSystemMetrics(SM_CXVIRTUALSCREEN / SM_CYVIRTUALSCREEN)`。
- **光标**：`GetCursorPos` / `SetCursorPos`（回放移动前的对齐用）。
- **全局热键**：`RegisterHotKey` / `UnregisterHotKey`（基于窗口句柄 `WM_HOTKEY`）。

## 5. 核心组件（`Core/`）

### 5.1 `InputRecorder`（录制器）

- `Start()`：在 UI 线程装 `WH_MOUSE_LL` 钩子。
- 钩子回调必须**快速返回**（低层钩子有 ~300ms 超时），所以回调内只把原始事件（消息类型、坐标、滚动量、时间戳）丢进一个 `ConcurrentQueue`（线程安全队列），立即返回。
- 一个后台聚合任务从队列取事件，按 **§5.2 聚合规则**合成 `ActionStep`，再通过 WPF `Dispatcher` 切回 UI 线程加入 `ObservableCollection`。
- `Stop()`：卸载钩子、刷新队列、停止聚合任务。实现 `IDisposable`。

### 5.2 录制聚合规则

原始消息：`MOUSEMOVE`、`L/R/M BUTTONDOWN`、`L/R/M BUTTONUP`、`MOUSEWHEEL`。

- **移动压缩**：连续 `MOUSEMOVE` 不逐个记录。当距上一次「已输出」的移动点：**水平距离 ≥ 5px，或时间 ≥ 50ms** 时，输出一个 `MouseMove` 步骤（阈值常量可配置）。
- **点击判定**：`BUTTONDOWN` 与同键 `BUTTONUP`：
  - 落点与抬起点距离 ≤ 5px 且间隔 ≤ 500ms → **单击**（按按键 → Left/Right/MiddleClick）。
  - 否则（左键且位移 > 5px）→ **拖拽** `Drag`（起点 = down 坐标，终点 `DragEndX/Y` = up 坐标）。右/中键不识别拖拽，按单击处理。
- **双击合并**：两个连续 `LeftClick`，落点距离 ≤ 5px 且间隔 ≤ 400ms → 合并为一个 `DoubleClick`。
- **滚轮**：`MOUSEWHEEL` → `Scroll` 步骤（`ScrollDelta = HIWORD(mouseData)`）。
- **延迟**：每步 `DelayBeforeMs = 当前事件时间戳 − 上一已输出步骤事件时间戳`（首步为 0）。

> 实现注记：`EventAggregator` 是对**整个事件流**的纯函数（便于单测）。实时录制时，移动压缩/点击/拖拽/滚轮即时输出；**双击合并**需要回看上一步，作为 `Stop()` 时的最终扫描处理（即录制中可能先显示为两个单击，停止时合并为双击），避免实时修订已显示步骤的复杂度。

### 5.3 `MacroPlayer`（播放器）

- `PlayAsync(MacroScript, CancellationToken)`：在后台 `Task` 执行。
- 对每次循环、每个步骤：
  1. 若 `CancellationToken` 已取消 → 立即跳出并返回。
  2. `await Task.Delay(max(0, step.DelayBeforeMs) / SpeedMultiplier, ct)`。
  3. 按 `Type` 执行 `SendInput`（移动 → 绝对定位移动；点击 → down/up；双击 → 两次 down/up；拖拽 → down、移动到终点、up；滚轮 → `MOUSEEVENTF_WHEEL` 带 delta）。
  4. 通过进度回调把「当前步骤索引」回报给 UI（Dispatcher 切线程）以高亮。
- `LoopCount == 0` 无限循环，直到取消。

### 5.4 `HotkeyService`（热键服务）

- `Register(hwnd)`：注册全局热键，映射到 `WM_HOTKEY`，窗口过程收到后触发 .NET 事件。
- 默认绑定：**F9 = 录制 开/关**、**F10 = 播放**、**F12 = 紧急停止**。键位常量集中、可改。
- `Unregister()`：实现 `IDisposable`，窗口关闭时调用。

## 6. 持久化（`Persistence/`）

`ScriptRepository`：

- `Save(MacroScript, path)` / `Load(path) → MacroScript`，用 `System.Text.Json`。
- JSON 包含脚本元数据 + 步骤数组。步骤用鉴别字段（`type`）做多态序列化，保证回放时可重建各字段。

## 7. UI（WPF / MVVM）

### 7.1 `MainViewModel`

- 持有 `ObservableCollection<ActionStep> Steps`、`MacroScript` 元数据、状态机（`Idle / Recording / Playing`）。
- 命令：`Record`（toggle）、`Play`、`Stop`、`Clear`、`Save`、`Load`、`AddStep`、`DeleteStep`、`MoveStepUp/Down`。
- 编排 `InputRecorder` / `MacroPlayer` / `HotkeyService` / `ScriptRepository`。
- 实现 `INotifyPropertyChanged`（或 `CommunityToolkit.Mvvm` 的 `ObservableObject` + `RelayCommand`）。

### 7.2 `MainWindow`

- **工具栏**：录制、播放、停止、清空、保存、加载；循环次数输入；倍速下拉（0.5 / 1 / 2 / 4）。
- **步骤列表**：`DataGrid` 绑定 `Steps`，列 = 序号 | 类型 | X | Y | 延迟(ms) | 详情。行内可编辑坐标/延迟/类型；右键或侧栏按钮删除、上移、下移、插入、手动新增。回放时高亮当前行。
- **状态栏**：状态（空闲/录制中/播放中）、步骤数、当前循环。

## 8. 安全与错误处理

- **紧急停止**：`F12` 触发后，立即 `cancellationTokenSource.Cancel()`（播放器在每个步骤前检查），并同时 `Stop()` 录制器卸载钩子。这是最高优先级路径，必须可靠。
- **钩子/热键回收**：`InputRecorder` 与 `HotkeyService` 均 `IDisposable`；窗口 `Closed` 与 `App` 退出时一定 `Dispose`（卸载钩子、注销热键），避免残留全局钩子。
- **失败处理**：装钩子失败 → 状态栏提示并阻止录制；`SendInput` 失败 → 记录日志，按配置「继续」或「停止」（v1 默认继续并记日志）。
- **超长延迟**：录制可能产生很长 `DelayBeforeMs`；v1 保留原值但允许手动编辑（后续可加「归一化延迟」）。

## 9. 线程模型

- 钩子在 UI 线程安装（WPF Dispatcher 有消息泵）；回调只入队，不在回调里做聚合。
- 聚合在后台线程；写回 `Steps` 经 `Dispatcher` 切 UI 线程。
- 播放在后台 `Task`；进度回报经 `Dispatcher`。
- 取消用 `CancellationToken`，紧急停止走同一令牌。

## 10. 测试策略（`AutoMouse.Tests/`，xUnit）

只测**纯逻辑**（不碰 Win32 / UI）：

- **步骤聚合**：喂构造的原始事件流，断言输出步骤（按下+抬起同点→单击；位移→拖拽；两击合并→双击；移动压缩阈值；滚轮 delta）。
- **延迟/倍速计算**：给定 `DelayBeforeMs` 与 `SpeedMultiplier`，断言实际等待。
- **JSON 往返**：构造脚本 → 序列化 → 反序列化 → 相等。
- Win32/UI 层靠手动集成验证。

聚合逻辑抽成一个**纯函数** `EventAggregator(IEnumerable<RawEvent>) → IReadOnlyList<ActionStep>`，便于单测。

## 11. 项目结构

```
AutoMouse/
├── AutoMouse.csproj            → <UseWPF>true</UseWPF>; net10.0-windows
├── App.xaml / App.xaml.cs
├── MainWindow.xaml / .xaml.cs
├── Core/
│   ├── ActionType.cs
│   ├── ActionStep.cs
│   ├── MacroScript.cs
│   ├── RawEvent.cs
│   ├── EventAggregator.cs      (纯函数，可测)
│   ├── InputRecorder.cs
│   ├── MacroPlayer.cs
│   └── HotkeyService.cs
├── Win32/
│   ├── NativeMethods.cs        (P/Invoke)
│   ├── Win32Structs.cs
│   └── Win32Constants.cs
├── Persistence/
│   └── ScriptRepository.cs     (JSON)
├── ViewModels/
│   └── MainViewModel.cs
└── AutoMouse.Tests/            (xUnit，纯逻辑)
    └── AutoMouse.Tests.csproj
```

## 12. 关键默认值

| 项 | 默认 |
|---|---|
| 录制热键 | F9（开关） |
| 播放热键 | F10 |
| 紧急停止热键 | F12 |
| 循环次数 | 1（0 = 无限） |
| 倍速 | 1.0 |
| 移动压缩阈值 | 距离 ≥ 5px 或 时间 ≥ 50ms |
| 单击判定 | 落点差 ≤ 5px 且 间隔 ≤ 500ms |
| 双击判定 | 同点 ≤ 5px 且 间隔 ≤ 400ms |
