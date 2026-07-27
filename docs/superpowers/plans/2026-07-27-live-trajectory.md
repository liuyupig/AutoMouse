# 录制时实时真实轨迹 实现计划（子项目 C）

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** 录制时全屏 overlay 实时绘制真实鼠标移动轨迹(一条 Polyline),与锚点共存;停止即清;不写进脚本。

**Architecture:** `InputRecorder` 把 MouseMove 分流到独立 `_trace` 队列 → `TraceUpdated` 事件(复用 100ms 循环,10Hz,UI 线程);`OverlayWindow` 加 `Polyline` + `SetLiveTrace()` 只改 Points、绕过 Redraw(Redraw 末尾重挂 Polyline 以免被 Clear 清掉);`MainViewModel` 在 `StartRecord` 显示 overlay 并订阅,`OnTraceUpdated` 转发,`StopRecord` 清;Esc 录制时不关。

**Tech Stack:** WPF、`WH_MOUSE_LL` hook、`System.Windows.Shapes.Polyline`、CommunityToolkit.Mvvm。

## Global Constraints

- **代码改动不 git commit**(用户约定)。计划中无 commit 步骤。
- **不动** `EventAggregator`(MouseMove 在 `:40` 仍被忽略)、`ScriptRepository`/脚本格式、录制页/播放页布局、节点 UI。
- 轨迹**不持久化** —— 不写入 `MacroScript`;播放页「显示轨迹」(A)仍是锚点中心连线。
- 测试: C 是 hook 捕获 + Polyline 实时渲染,依赖 Win32/UI,难单测;用 `dotnet build`(0 错误) + `dotnet test`(现有 94 不回归) + 手动视觉验收。
- 坐标系: hook 给的是物理 px;overlay 用 `DipX(px - _originX)` 映射(`OverlayWindow.xaml.cs:89-93`)。

## File Structure

- Modify: `Core/InputRecorder.cs`(`_trace`/`TraceUpdated`/HookCallback 分流/PublishTrace/Stop 清)、`Overlay/OverlayWindow.xaml.cs`(`LiveTraceStroke`/`_liveTrace`/`SetLiveTrace`/Redraw 重挂)、`ViewModels/MainViewModel.cs`(订阅/OnTraceUpdated/StartRecord 显示/StopRecord 清)、`MainWindow.xaml.cs`(Esc 录制时不关)

---

### Task 1: InputRecorder 轨迹捕获(MouseMove 分流到独立队列)

**Files:** `Core/InputRecorder.cs`
**Interfaces:** Produces `event Action<IReadOnlyList<RawEvent>>? TraceUpdated`(供 Task 3 订阅)。

- [ ] **Step 1: 加 `_trace` 队列 + `TraceUpdated` 事件**

把 `InputRecorder.cs:13-19` 的：
```csharp
    private readonly ConcurrentQueue<RawEvent> _events = new();
    private readonly SynchronizationContext _syncCtx;
    private CancellationTokenSource? _cts;
    private Task? _loop;

    /// <summary>Raised on the captured (UI) thread with the current aggregated step list.</summary>
    public event Action<IReadOnlyList<ActionStep>>? StepsUpdated;
```
改为：
```csharp
    private readonly ConcurrentQueue<RawEvent> _events = new();
    private readonly ConcurrentQueue<RawEvent> _trace = new();   // raw MouseMove points for the live trajectory overlay
    private readonly SynchronizationContext _syncCtx;
    private CancellationTokenSource? _cts;
    private Task? _loop;

    /// <summary>Raised on the captured (UI) thread with the current aggregated step list.</summary>
    public event Action<IReadOnlyList<ActionStep>>? StepsUpdated;
    /// <summary>Raised on the captured (UI) thread with raw MouseMove points collected since the last raise (live trajectory).</summary>
    public event Action<IReadOnlyList<RawEvent>>? TraceUpdated;
```

- [ ] **Step 2: `Start` 清 `_trace`**

把 `InputRecorder.cs:31` 的：
```csharp
        while (_events.TryDequeue(out _)) { }
```
改为：
```csharp
        while (_events.TryDequeue(out _)) { }
        while (_trace.TryDequeue(out _)) { }
```

- [ ] **Step 3: 100ms 循环里加 `PublishTrace()`**

把 `InputRecorder.cs:59-61` 的：
```csharp
            try { await Task.Delay(100, ct).ConfigureAwait(false); }
            catch (TaskCanceledException) { break; }
            PublishSnapshot();
```
改为：
```csharp
            try { await Task.Delay(100, ct).ConfigureAwait(false); }
            catch (TaskCanceledException) { break; }
            PublishSnapshot();
            PublishTrace();
```

- [ ] **Step 4: 新增 `PublishTrace()` 方法**

把 `InputRecorder.cs:65-70` 的：
```csharp
    private void PublishSnapshot()
    {
        var snapshot = _events.ToArray();
        var steps = EventAggregator.Aggregate(snapshot);
        _syncCtx.Post(_ => StepsUpdated?.Invoke(steps), null);
    }
```
改为：
```csharp
    private void PublishSnapshot()
    {
        var snapshot = _events.ToArray();
        var steps = EventAggregator.Aggregate(snapshot);
        _syncCtx.Post(_ => StepsUpdated?.Invoke(steps), null);
    }

    private void PublishTrace()
    {
        var trace = _trace.ToArray();
        if (trace.Length == 0) return;
        _syncCtx.Post(_ => TraceUpdated?.Invoke(trace), null);
    }
```

- [ ] **Step 5: `HookCallback` 分流 MouseMove**

把 `InputRecorder.cs:76-79` 的：
```csharp
            var info = Marshal.PtrToStructure<MSLLHOOKSTRUCT>(lParam);
            var (type, scroll) = MouseMessageTranslator.Translate(wParam.ToInt32(), info.mouseData);
            if (type.HasValue && type.Value != RawEventType.MouseMove)
                _events.Enqueue(new RawEvent(type.Value, info.pt.X, info.pt.Y, scroll, info.time));
```
改为：
```csharp
            var info = Marshal.PtrToStructure<MSLLHOOKSTRUCT>(lParam);
            var (type, scroll) = MouseMessageTranslator.Translate(wParam.ToInt32(), info.mouseData);
            if (type.HasValue)
            {
                var target = type.Value == RawEventType.MouseMove ? _trace : _events;
                target.Enqueue(new RawEvent(type.Value, info.pt.X, info.pt.Y, scroll, info.time));
            }
```

- [ ] **Step 6: `Stop` 清 `_trace`**

把 `InputRecorder.cs:52-53` 的：
```csharp
        PublishSnapshot(); // final pass (applies double-click merge)
    }
```
改为：
```csharp
        PublishSnapshot(); // final pass (applies double-click merge)
        while (_trace.TryDequeue(out _)) { } // discard live-trace buffer; post-record editing uses anchor connectors only
    }
```

- [ ] **Step 7: 构建 + 测试**

Run: `dotnet build` → Expected: 0 错误。
Run: `dotnet test --nologo` → Expected: 失败 0，通过 94。

---

### Task 2: OverlayWindow Polyline 渲染

**Files:** `Overlay/OverlayWindow.xaml.cs`
**Interfaces:** Produces `OverlayWindow.SetLiveTrace(IReadOnlyList<RawEvent>)`(供 Task 3 调用)。

- [ ] **Step 1: 加 `LiveTraceStroke` 画笔**

把 `OverlayWindow.xaml.cs:30` 的：
```csharp
    private static readonly DoubleCollection DashPattern = new() { 4.0, 3.0 };
```
改为：
```csharp
    private static readonly DoubleCollection DashPattern = new() { 4.0, 3.0 };
    // Live mouse-movement trajectory during recording (semi-transparent teal).
    private static readonly Brush LiveTraceStroke = new SolidColorBrush(Color.FromArgb(0xCC, 0x26, 0xC6, 0xDA));
```

- [ ] **Step 2: 加 `_liveTrace` 字段**

把 `OverlayWindow.xaml.cs:32-34` 的：
```csharp
    private ObservableCollection<ActionStep>? _steps;
    private Action<int>? _stepMutated;  // index of the step that was edited
    private int _dragStepIndex = -1;
```
改为：
```csharp
    private ObservableCollection<ActionStep>? _steps;
    private Action<int>? _stepMutated;  // index of the step that was edited
    private Polyline? _liveTrace;       // live mouse trajectory during recording (kept across redraws)
    private int _dragStepIndex = -1;
```

- [ ] **Step 3: 新增 `SetLiveTrace` + `NewLiveTrace`**

把 `OverlayWindow.xaml.cs:62-65` 的：
```csharp
        Redraw();
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
```
改为：
```csharp
        Redraw();
    }

    /// <summary>Append live mouse-move points to the trajectory polyline. Bypasses Redraw (per-frame cost is flat regardless of point count). Empty list clears the visible trace.</summary>
    public void SetLiveTrace(IReadOnlyList<RawEvent> pts)
    {
        if (!IsLoaded) return;
        if (pts.Count == 0) { if (_liveTrace is not null) _liveTrace.Points.Clear(); return; }
        _liveTrace ??= NewLiveTrace();
        var pc = _liveTrace.Points;
        foreach (var p in pts)
            pc.Add(new Point(DipX(p.X - _originX), DipY(p.Y - _originY)));
    }

    private Polyline NewLiveTrace()
    {
        var pl = new Polyline
        {
            Stroke = LiveTraceStroke,
            StrokeThickness = 1.5,
            StrokeLineJoin = PenLineJoin.Round,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round,
        };
        Surface.Children.Insert(0, pl); // under anchors
        return pl;
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
```

- [ ] **Step 4: `Redraw` 清屏后重挂 `_liveTrace`**

把 `OverlayWindow.xaml.cs:99-101` 的：
```csharp
        if (_steps is null || !IsLoaded) return;
        Surface.Children.Clear();
        if (_steps.Count == 0) return;
```
改为：
```csharp
        if (_steps is null || !IsLoaded) return;
        Surface.Children.Clear();
        if (_liveTrace is not null) Surface.Children.Insert(0, _liveTrace); // keep live trace across redraws
        if (_steps.Count == 0) return;
```

- [ ] **Step 5: 构建 + 测试**

Run: `dotnet build` → Expected: 0 错误。
Run: `dotnet test --nologo` → Expected: 失败 0，通过 94。

---

### Task 3: 生命周期接线(MainViewModel 订阅/转发 + Esc)

**Files:** `ViewModels/MainViewModel.cs`、`MainWindow.xaml.cs`
**Interfaces:** Consumes Task 1 的 `TraceUpdated`、Task 2 的 `SetLiveTrace`。

- [ ] **Step 1: ctor 订阅 `TraceUpdated`**

把 `MainViewModel.cs` 的：
```csharp
        _recorder.StepsUpdated += OnStepsUpdated;
        _hotkeys.Triggered += OnHotkey;
```
改为：
```csharp
        _recorder.StepsUpdated += OnStepsUpdated;
        _recorder.TraceUpdated += OnTraceUpdated;
        _hotkeys.Triggered += OnHotkey;
```

- [ ] **Step 2: 新增 `OnTraceUpdated` 转发**

把 `MainViewModel.cs` 的 `OnStepsUpdated` 末尾 `}` 之后插入（紧跟该方法）：
```csharp
    private void OnStepsUpdated(IReadOnlyList<ActionStep> steps)
    {
        var list = SelectedOperation?.Steps;
        if (list is null) return;
        list.Clear();
        foreach (var s in steps) list.Add(s);
        Status = State == AppState.Recording
            ? $"录制中 · 已捕获 {list.Count} 步"
            : $"已录制 {list.Count} 步";
    }
```
改为（追加一个方法）：
```csharp
    private void OnStepsUpdated(IReadOnlyList<ActionStep> steps)
    {
        var list = SelectedOperation?.Steps;
        if (list is null) return;
        list.Clear();
        foreach (var s in steps) list.Add(s);
        Status = State == AppState.Recording
            ? $"录制中 · 已捕获 {list.Count} 步"
            : $"已录制 {list.Count} 步";
    }

    private void OnTraceUpdated(IReadOnlyList<RawEvent> pts)
    {
        if (State == AppState.Recording && _overlay is { IsVisible: true })
            _overlay.SetLiveTrace(pts);
    }
```

- [ ] **Step 3: `StartRecord` 显示 overlay**

把 `MainViewModel.cs` 中 `StartRecord` 的：
```csharp
            _recorder.Start();
            State = AppState.Recording;
            Status = "录制中…（只记点击/滚动/拖拽，再按 F9 停止）";
```
改为：
```csharp
            _recorder.Start();
            ShowOverlay(); // live-trajectory overlay follows the cursor during recording
            State = AppState.Recording;
            Status = "录制中…（实时显示鼠标轨迹，再按 F9 停止）";
```

- [ ] **Step 4: `StopRecord` 清轨迹**

把 `MainViewModel.cs` 中 `StopRecord` 的：
```csharp
        _recorder.Stop();
        var steps = SelectedOperation?.Steps;
```
改为：
```csharp
        _recorder.Stop();
        _overlay?.SetLiveTrace(Array.Empty<RawEvent>()); // clear live trace before entering edit mode
        var steps = SelectedOperation?.Steps;
```

- [ ] **Step 5: Esc 录制时不关 overlay**

把 `MainWindow.xaml.cs:32-36` 的：
```csharp
    protected override void OnPreviewKeyDown(System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == System.Windows.Input.Key.Escape) _vm.HideTrajectoryOverlay();
        base.OnPreviewKeyDown(e);
    }
```
改为：
```csharp
    protected override void OnPreviewKeyDown(System.Windows.Input.KeyEventArgs e)
    {
        // During recording the overlay shows the live trajectory; Esc must not close it (F9 stops).
        if (e.Key == System.Windows.Input.Key.Escape && _vm.State != AppState.Recording)
            _vm.HideTrajectoryOverlay();
        base.OnPreviewKeyDown(e);
    }
```

- [ ] **Step 6: 构建 + 测试**

Run: `dotnet build` → Expected: 0 错误。
Run: `dotnet test --nologo` → Expected: 失败 0，通过 94。

- [ ] **Step 7: 手动验收**

运行应用,核对：
1. 按 F9 开始录制 → 全屏 overlay 出现,移动鼠标可见**实时青绿折线**跟随真实路径。
2. 录制中点击/滚动/拖拽 → 锚点出现并与轨迹**同屏共存**;轨迹持续延伸。
3. 录制中按 Esc → overlay **不关闭**;F9 正常停止。
4. 停止录制(F9) → 轨迹消失,进入锚点编辑态(拖拽矩形调整,现状不变)。
5. 保存脚本 → json **不含**轨迹点(体积与无此功能时一致);重新加载、播放,「显示轨迹」仍是锚点中心连线。
6. 现有 94 个单元测试保持通过。

---

## Self-Review

**1. Spec 覆盖：**
- 实时折线 → Task 1 捕获 + Task 2 渲染 + Task 3 接线 ✓
- 与锚点共存 → Task 2 Step 4(Redraw 重挂 Polyline,锚点 Add 在上)+ Task 3 OnStepsUpdated 已驱动锚点 Redraw ✓
- 停止即清 → Task 1 Step 6(Stop 清 _trace)+ Task 3 Step 4(SetLiveTrace 空) ✓
- 不持久化 → Global Constraints;不动 ScriptRepository/MacroScript ✓
- Esc 录制时不关 → Task 3 Step 5 ✓
- 不动 EventAggregator → Global Constraints ✓

**2. Placeholder scan：** 无 TBD/TODO;每个 Edit 含完整 old/new 代码;命令含预期输出。✓

**3. 类型/名称一致性：** `TraceUpdated`(event Action<IReadOnlyList<RawEvent>>)、`PublishTrace`、`_trace`、`SetLiveTrace(IReadOnlyList<RawEvent>)`、`NewLiveTrace`、`_liveTrace`、`LiveTraceStroke`、`OnTraceUpdated` 在 Task 1→2→3 间一致;`RawEvent`(AutoMouse.Core,MainViewModel 已 using)、`Polyline`/`Point`/`PenLineJoin`(System.Windows.Shapes/Media,OverlayWindow 已 using)、`AppState.Recording` 在各 Task 间匹配。✓
