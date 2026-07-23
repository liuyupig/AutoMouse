namespace AutoMouse.Core;

public static class PlaybackTiming
{
    /// <summary>Actual milliseconds to wait before a step, honoring the playback speed multiplier.</summary>
    public static int ActualDelayMs(ActionStep step, double speedMultiplier)
    {
        if (speedMultiplier <= 0) speedMultiplier = 1.0;
        int raw = Math.Max(0, step.DelayBeforeMs);
        return (int)Math.Round(raw / speedMultiplier);
    }
}
