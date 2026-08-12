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

    /// <summary>播放/预览落点：目标框(Width/Height &gt; 0)内随机一点；无框则精确点 (X,Y)。
    /// MacroPlayer 实际播放与 PlaybackPath 预览共用此逻辑，避免两者各维护一套而漂移
    /// （曾导致预览恒取左上角 (X,Y)、与播放的框内随机落点不一致）。</summary>
    public IntPoint LandingPoint(Random rng) => LandingIn(X, Y, Width, Height, rng);

    /// <summary>拖拽终点落点：DragEnd 框内随机一点；无框则精确 (DragEndX,DragEndY)（缺省回退到起点）。</summary>
    public IntPoint DragEndLandingPoint(Random rng) =>
        LandingIn(DragEndX ?? X, DragEndY ?? Y, DragEndWidth, DragEndHeight, rng);

    private static IntPoint LandingIn(int x, int y, int? w, int? h, Random rng)
    {
        int ww = w ?? 0, hh = h ?? 0;
        return (ww > 0 && hh > 0) ? new IntRect(x, y, ww, hh).RandomPoint(rng) : new IntPoint(x, y);
    }
}
