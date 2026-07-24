namespace AutoMouse.Core;

/// <summary>Human-like move duration: grows with distance, clamped to [80,600]ms, ÷ speed.</summary>
public static class MoveTiming
{
    public static int DurationMs(double distance, double speedMultiplier)
    {
        if (speedMultiplier <= 0) speedMultiplier = 1.0;
        double raw = Math.Clamp(distance * 1.2, 80.0, 600.0) / speedMultiplier;
        return (int)Math.Round(raw);
    }
}
