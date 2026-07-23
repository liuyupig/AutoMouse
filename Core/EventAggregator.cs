namespace AutoMouse.Core;

/// <summary>
/// Pure function: converts a raw hook-event stream into a list of action steps.
/// Three passes: (1) primitive steps with absolute times, (2) double-click merge, (3) delay assignment.
/// </summary>
public static class EventAggregator
{
    private sealed record AggStep(
        ActionType Type, int X, int Y, MouseButton? Button,
        int? ScrollDelta, int? DragEndX, int? DragEndY, long AbsTimeMs);

    public static IReadOnlyList<ActionStep> Aggregate(IEnumerable<RawEvent> events)
    {
        var primitives = new List<AggStep>();
        int? lastMoveX = null, lastMoveY = null;
        long? lastMoveTime = null;
        var downs = new Dictionary<MouseButton, (int X, int Y, long T)>();

        foreach (var e in events)
        {
            switch (e.Type)
            {
                case RawEventType.MouseMove:
                    bool far = lastMoveX is null
                        || Distance(e.X, e.Y, lastMoveX!.Value, lastMoveY!.Value) >= RecordingThresholds.MoveDistancePx;
                    bool stale = lastMoveTime is null
                        || (e.TimestampMs - lastMoveTime.Value) >= RecordingThresholds.MoveTimeMs;
                    if (far || stale)
                    {
                        primitives.Add(new AggStep(ActionType.MouseMove, e.X, e.Y, null, null, null, null, e.TimestampMs));
                        lastMoveX = e.X; lastMoveY = e.Y; lastMoveTime = e.TimestampMs;
                    }
                    break;

                case RawEventType.LeftDown:
                    downs[MouseButton.Left] = (e.X, e.Y, e.TimestampMs); break;
                case RawEventType.RightDown:
                    downs[MouseButton.Right] = (e.X, e.Y, e.TimestampMs); break;
                case RawEventType.MiddleDown:
                    downs[MouseButton.Middle] = (e.X, e.Y, e.TimestampMs); break;

                case RawEventType.LeftUp:
                    ResolveUp(MouseButton.Left, e, primitives, downs); break;
                case RawEventType.RightUp:
                    ResolveUp(MouseButton.Right, e, primitives, downs); break;
                case RawEventType.MiddleUp:
                    ResolveUp(MouseButton.Middle, e, primitives, downs); break;

                case RawEventType.Wheel:
                    primitives.Add(new AggStep(ActionType.Scroll, e.X, e.Y, null, e.ScrollDelta, null, null, e.TimestampMs));
                    break;
            }
        }

        var merged = MergeDoubleClicks(primitives);
        return AssignDelays(merged);
    }

    private static void ResolveUp(MouseButton button, RawEvent e, List<AggStep> primitives,
        Dictionary<MouseButton, (int X, int Y, long T)> downs)
    {
        if (!downs.TryGetValue(button, out var down))
            return;
        downs.Remove(button);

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
            primitives.Add(new AggStep(type, e.X, e.Y, button, null, null, null, e.TimestampMs));
        }
        else if (button == MouseButton.Left && !sameSpot)
        {
            primitives.Add(new AggStep(ActionType.Drag, down.X, down.Y, MouseButton.Left, null, e.X, e.Y, e.TimestampMs));
        }
        else
        {
            // right/middle with movement -> single click at release position (no drag for R/M in v1)
            var type = button == MouseButton.Right ? ActionType.RightClick : ActionType.MiddleClick;
            primitives.Add(new AggStep(type, e.X, e.Y, button, null, null, null, e.TimestampMs));
        }
    }

    private static List<AggStep> MergeDoubleClicks(List<AggStep> steps)
    {
        var result = new List<AggStep>();
        int i = 0;
        while (i < steps.Count)
        {
            var cur = steps[i];
            if (cur.Type == ActionType.LeftClick && i + 1 < steps.Count && steps[i + 1].Type == ActionType.LeftClick)
            {
                var next = steps[i + 1];
                bool closePos = Distance(cur.X, cur.Y, next.X, next.Y) <= RecordingThresholds.DoubleClickMovePx;
                bool closeTime = (next.AbsTimeMs - cur.AbsTimeMs) <= RecordingThresholds.DoubleClickTimeMs;
                if (closePos && closeTime)
                {
                    result.Add(cur with { Type = ActionType.DoubleClick });
                    i += 2;
                    continue;
                }
            }
            result.Add(cur);
            i++;
        }
        return result;
    }

    private static List<ActionStep> AssignDelays(List<AggStep> steps)
    {
        var result = new List<ActionStep>(steps.Count);
        long? prevTime = null;
        foreach (var s in steps)
        {
            int delay = prevTime is null ? 0 : (int)Math.Clamp(s.AbsTimeMs - prevTime.Value, 0, int.MaxValue);
            result.Add(new ActionStep(s.Type, s.X, s.Y, s.Button, s.ScrollDelta, s.DragEndX, s.DragEndY, delay));
            prevTime = s.AbsTimeMs;
        }
        return result;
    }

    private static int Distance(int x1, int y1, int x2, int y2)
    {
        int dx = x1 - x2, dy = y1 - y2;
        return (int)Math.Sqrt(dx * dx + dy * dy);
    }
}
