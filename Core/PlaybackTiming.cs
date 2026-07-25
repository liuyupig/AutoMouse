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

    /// <summary>Random pre-step delay in [min, max] (inclusive). min = max(0, DelayBeforeMs);
    /// max = DelayMaxMs when it is set and greater than min, else min.</summary>
    public static int RandomDelayMs(ActionStep step, Random rng)
    {
        int min = Math.Max(0, step.DelayBeforeMs);
        int? dm = step.DelayMaxMs;
        int max = (dm is int mx && mx > min) ? mx : min;
        return min == max ? min : rng.Next(min, max + 1);
    }

    /// <summary>Splits totalMs across `segments` with an ease-in/out (cosine) profile.
    /// Returns ints summing exactly to totalMs (rounding error absorbed by the last segment).</summary>
    public static int[] Distribute(int totalMs, int segments)
    {
        if (segments <= 0) return Array.Empty<int>();
        if (segments == 1) return new[] { totalMs };

        var weights = new double[segments];
        double sum = 0;
        for (int i = 0; i < segments; i++)
        {
            double t = (i + 0.5) / segments;                 // 0..1
            // 1+cos(2πt): weight peaks at the ends (t→0/1) and dips in the middle (t=0.5),
            // so each segment's delay is large at the ends and small in the middle —
            // i.e. slow-fast-slow (smooth accelerate → cruise → decelerate) per spec §6 ease-in/out.
            double w = 0.5 * (1.0 + Math.Cos(2.0 * Math.PI * t));
            weights[i] = w;
            sum += w;
        }

        var delays = new int[segments];
        int allocated = 0;
        for (int i = 0; i < segments - 1; i++)
        {
            delays[i] = (int)Math.Round(totalMs * weights[i] / sum);
            allocated += delays[i];
        }
        delays[segments - 1] = totalMs - allocated;           // absorb rounding
        return delays;
    }
}
