using System.Collections.Concurrent;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Threading;
using AutoMouse.Win32;

namespace AutoMouse.Core;

public sealed class InputRecorder : IDisposable
{
    private IntPtr _hook = IntPtr.Zero;
    private NativeMethods.LowLevelMouseProc? _proc; // keep delegate alive (GC)
    private readonly ConcurrentQueue<RawEvent> _events = new();
    private readonly SynchronizationContext _syncCtx;
    private CancellationTokenSource? _cts;
    private Task? _loop;

    /// <summary>Raised on the captured (UI) thread with the current aggregated step list.</summary>
    public event Action<IReadOnlyList<ActionStep>>? StepsUpdated;

    public bool IsRecording => _hook != IntPtr.Zero;

    /// <summary>True while capture is paused (hook still installed, events dropped). Set via Pause/Resume.</summary>
    public bool IsPaused { get; private set; }

    /// <summary>Pause capture without uninstalling the hook: incoming mouse events are dropped until Resume.</summary>
    public void Pause() => IsPaused = true;

    /// <summary>Resume capture after a Pause.</summary>
    public void Resume() => IsPaused = false;

    public InputRecorder()
    {
        _syncCtx = SynchronizationContext.Current ?? new SynchronizationContext();
    }

    public void Start()
    {
        if (IsRecording) return;
        IsPaused = false;
        while (_events.TryDequeue(out _)) { }

        _proc = HookCallback;
        IntPtr hMod = NativeMethods.GetModuleHandle(null);
        _hook = NativeMethods.SetWindowsHookEx(Win32Constants.WH_MOUSE_LL, _proc, hMod, 0);
        if (_hook == IntPtr.Zero)
            throw new Win32Exception(Marshal.GetLastWin32Error(), "Failed to install low-level mouse hook.");

        _cts = new CancellationTokenSource();
        _loop = Task.Run(() => AggregationLoopAsync(_cts.Token));
    }

    public void Stop()
    {
        IsPaused = false;
        if (!IsRecording) return;
        NativeMethods.UnhookWindowsHookEx(_hook);
        _hook = IntPtr.Zero;

        _cts?.Cancel();
        try { _loop?.Wait(); } catch { /* aggregation loop cancelled */ }

        PublishSnapshot(); // final pass (applies double-click merge)
    }

    private async Task AggregationLoopAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try { await Task.Delay(100, ct).ConfigureAwait(false); }
            catch (TaskCanceledException) { break; }
            PublishSnapshot();
        }
    }

    private void PublishSnapshot()
    {
        var snapshot = _events.ToArray();
        var steps = EventAggregator.Aggregate(snapshot);
        _syncCtx.Post(_ => StepsUpdated?.Invoke(steps), null);
    }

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

    public void Dispose()
    {
        if (IsRecording) Stop();
    }
}
