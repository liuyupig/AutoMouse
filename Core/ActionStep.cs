using System.Text.Json.Serialization;

namespace AutoMouse.Core;

/// <summary>One recorded/edited operation. Record value equality; mutable for data binding.</summary>
public sealed record ActionStep
{
    public ActionType Type { get; set; }
    public int X { get; set; }
    public int Y { get; set; }
    public MouseButton? Button { get; set; }
    public int? ScrollDelta { get; set; }
    public int? DragEndX { get; set; }
    public int? DragEndY { get; set; }
    public int DelayBeforeMs { get; set; }

    // Target rectangle (top-left = X,Y). Null/0 ⇒ exact point. New in anchor-rect refactor.
    public int? Width { get; set; }
    public int? Height { get; set; }
    public int? DragEndWidth { get; set; }   // drag end-rect size
    public int? DragEndHeight { get; set; }

    // Per-step randomized delay upper bound (ms). Null ⇒ fixed delay (= DelayBeforeMs). New in UX optimizations.
    public int? DelayMaxMs { get; set; }
    // How the cursor moves TO this step. Null ⇒ Human (jittered). New in UX optimizations.
    public MoveMode? MoveMode { get; set; }

    // Runtime-only: whether this step is checked for playback on the Play page. Not persisted.
    [JsonIgnore]
    public bool IsEnabled { get; set; } = true;

    [JsonIgnore]
    public string Detail => Type switch
    {
        ActionType.Drag => $"拖拽 → ({DragEndX}, {DragEndY})",
        ActionType.Scroll => $"滚轮 Δ={ScrollDelta}",
        ActionType.MouseMove => "移动",
        ActionType.Wait => "等待",
        _ => Button?.ToString() ?? "",
    };

    public ActionStep() { }

    public ActionStep(ActionType type, int x, int y, MouseButton? button,
                      int? scrollDelta, int? dragEndX, int? dragEndY, int delayBeforeMs,
                      int? width = null, int? height = null,
                      int? dragEndWidth = null, int? dragEndHeight = null,
                      int? delayMaxMs = null, MoveMode? moveMode = null)
    {
        Type = type;
        X = x; Y = y;
        Button = button;
        ScrollDelta = scrollDelta;
        DragEndX = dragEndX; DragEndY = dragEndY;
        DelayBeforeMs = delayBeforeMs;
        Width = width; Height = height;
        DragEndWidth = dragEndWidth; DragEndHeight = dragEndHeight;
        DelayMaxMs = delayMaxMs;
        MoveMode = moveMode;
    }
}
