namespace AutoMouse.Core;

public sealed class MacroScript
{
    public string Name { get; set; } = "Untitled";
    public List<ActionStep> Steps { get; set; } = new();
    /// <summary>Loop count. 0 = infinite.</summary>
    public int LoopCount { get; set; } = 1;
    /// <summary>Playback speed multiplier (&gt;0). Actual delay = DelayBeforeMs / SpeedMultiplier.</summary>
    public double SpeedMultiplier { get; set; } = 1.0;
}
