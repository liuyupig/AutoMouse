// Core/EventAggregator.cs
using System.Collections.Generic;

namespace AutoMouse.Core;

/// <summary>
/// Converts a raw hook-event stream into anchor steps (clicks / scroll / drag only).
/// Pure MouseMove is dropped. Each anchor gets a default rectangle centered on its point.
/// </summary>
/// <remarks>
/// Stateful &amp; incremental: feed events one at a time via <see cref="Process"/>. Each completed
/// primitive (click / scroll / drag-end) returns a <see cref="StepChange"/> — either <see cref="ChangeKind.Append"/>
/// (a new step) or <see cref="ChangeKind.ReplaceLast"/> (a click merged into a double-click, rewriting
/// the previous step in place). Incremental output is exactly what the full-rebuild path used to produce,
/// so consumers can append/replace instead of clearing &amp; rebuilding — which is what lets user edits
/// during a recording pause survive (the list is no longer overwritten on every capture).
/// The static <see cref="Aggregate"/> convenience wraps <see cref="Process"/> for batch use and stays
/// back-compatible with the original pure-function semantics/tests.
/// </remarks>
public sealed class EventAggregator
{
    private const int H = RecordingThresholds.DefaultTargetSize / 2;
    private const int S = RecordingThresholds.DefaultTargetSize;

    private readonly Dictionary<MouseButton, (int X, int Y, long T)> _downs = new();
    private ActionStep? _last;        // last emitted step (for double-click merge + delay reuse)
    private long _lastTimeMs;         // abs time of the last emitted step (for the next step's delay)

    /// <summary>Process one raw event. Returns null while a primitive is still in progress (a bare
    /// button-down); otherwise the <see cref="StepChange"/> to apply (Append or ReplaceLast).</summary>
    public StepChange? Process(RawEvent e)
    {
        switch (e.Type)
        {
            case RawEventType.LeftDown:   _downs[MouseButton.Left]   = (e.X, e.Y, e.TimestampMs); return null;
            case RawEventType.RightDown:  _downs[MouseButton.Right]  = (e.X, e.Y, e.TimestampMs); return null;
            case RawEventType.MiddleDown: _downs[MouseButton.Middle] = (e.X, e.Y, e.TimestampMs); return null;

            case RawEventType.LeftUp:   return ResolveUp(MouseButton.Left, e);
            case RawEventType.RightUp:  return ResolveUp(MouseButton.Right, e);
            case RawEventType.MiddleUp: return ResolveUp(MouseButton.Middle, e);

            case RawEventType.Wheel:
                return Emit(new Primitive(ActionType.Scroll, e.X - H, e.Y - H, null, e.ScrollDelta,
                                          null, null, S, S, null, null, e.TimestampMs));
            default: // RawEventType.MouseMove intentionally ignored.
                return null;
        }
    }

    /// <summary>Discard in-progress button presses. Called when capture pauses mid-press so a stray
    /// up after resume can't pair with a stale down into a phantom long drag/click.</summary>
    public void DropPending() => _downs.Clear();

    /// <summary>Process a completed primitive: either merge it with the previous LeftClick into a
    /// double-click (ReplaceLast) or append it as a new step (Append).</summary>
    private StepChange Emit(Primitive p)
    {
        // Double-click = two consecutive LeftClicks, close in space & time. The merged step inherits
        // the FIRST click's position and delay (only the type flips), matching the old MergeDoubleClicks.
        if (p.Type == ActionType.LeftClick
            && _last is { Type: ActionType.LeftClick }
            && Distance(p.X, p.Y, _last.X, _last.Y) <= RecordingThresholds.DoubleClickMovePx
            && p.AbsTimeMs - _lastTimeMs <= RecordingThresholds.DoubleClickTimeMs)
        {
            var merged = _last with { Type = ActionType.DoubleClick };
            _last = merged;                 // _lastTimeMs intentionally unchanged (still the first click's time)
            return new StepChange(ChangeKind.ReplaceLast, merged);
        }

        int delay = _last is null ? 0 : (int)Math.Clamp(p.AbsTimeMs - _lastTimeMs, 0, int.MaxValue);
        var step = new ActionStep(p.Type, p.X, p.Y, p.Button, p.ScrollDelta, p.DragEndX, p.DragEndY, delay,
                                  p.Width, p.Height, p.DragEndWidth, p.DragEndHeight);
        _last = step;
        _lastTimeMs = p.AbsTimeMs;
        return new StepChange(ChangeKind.Append, step);
    }

    private StepChange? ResolveUp(MouseButton button, RawEvent e)
    {
        if (!_downs.TryGetValue(button, out var down)) return null;
        _downs.Remove(button);

        int moved = Distance(down.X, down.Y, e.X, e.Y);
        long elapsed = e.TimestampMs - down.T;
        bool sameSpot = moved <= RecordingThresholds.ClickMovePx;
        bool quick = elapsed <= RecordingThresholds.ClickTimeMs;

        if (sameSpot && quick)
        {
            var type = button switch
            {
                MouseButton.Left => ActionType.LeftClick,
                MouseButton.Right => ActionType.RightClick,
                _ => ActionType.MiddleClick,
            };
            return Emit(new Primitive(type, e.X - H, e.Y - H, button, null, null, null, S, S, null, null, e.TimestampMs));
        }
        if (button == MouseButton.Left && !sameSpot)
        {
            return Emit(new Primitive(ActionType.Drag, down.X - H, down.Y - H, MouseButton.Left,
                                      null, e.X - H, e.Y - H, S, S, S, S, e.TimestampMs));
        }
        {
            // Preserves prior behaviour: right/middle (and slow in-place left) resolve to a click type.
            var type = button == MouseButton.Right ? ActionType.RightClick : ActionType.MiddleClick;
            return Emit(new Primitive(type, e.X - H, e.Y - H, button, null, null, null, S, S, null, null, e.TimestampMs));
        }
    }

    private static int Distance(int x1, int y1, int x2, int y2)
    {
        int dx = x1 - x2, dy = y1 - y2;
        return (int)Math.Sqrt(dx * dx + dy * dy);
    }

    /// <summary>Batch convenience: process a full event stream and return the final step list.
    /// Equivalent to feeding the same events one-by-one through <see cref="Process"/>. Kept so the
    /// original pure-function call sites and tests keep working unchanged.</summary>
    public static IReadOnlyList<ActionStep> Aggregate(IEnumerable<RawEvent> events)
    {
        var agg = new EventAggregator();
        var result = new List<ActionStep>();
        foreach (var e in events)
        {
            var c = agg.Process(e);
            if (!c.HasValue) continue;
            if (c.Value.Kind == ChangeKind.Append) result.Add(c.Value.Step);
            else if (result.Count > 0) result[result.Count - 1] = c.Value.Step;
            else result.Add(c.Value.Step);
        }
        return result;
    }

    private readonly record struct Primitive(
        ActionType Type, int X, int Y, MouseButton? Button,
        int? ScrollDelta, int? DragEndX, int? DragEndY,
        int? Width, int? Height, int? DragEndWidth, int? DragEndHeight,
        long AbsTimeMs);
}
