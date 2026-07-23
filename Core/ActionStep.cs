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
                      int? scrollDelta, int? dragEndX, int? dragEndY, int delayBeforeMs)
    {
        Type = type;
        X = x;
        Y = y;
        Button = button;
        ScrollDelta = scrollDelta;
        DragEndX = dragEndX;
        DragEndY = dragEndY;
        DelayBeforeMs = delayBeforeMs;
    }
}
