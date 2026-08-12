namespace AutoMouse.Core;

/// <summary>
/// Generates a human-like cursor path between two points: the straight line is treated as a "tube"
/// (oriented rectangle) of width = band; interior waypoints advance monotonically along the axis and
/// take a lateral offset perpendicular to it. The offset is a smooth, mean-reverting wobble (a low-pass
/// filter chasing a fresh random target each step) tapered to zero at both ends with sin(π·t), so the
/// path leaves and arrives cleanly and drifts only gently mid-flight — not a per-point zigzag. The
/// low-pass keeps successive offsets autocorrelated and bounded within ±band/2. Endpoints are exact.
/// Pure function; inject Random for deterministic tests.
/// </summary>
public static class HumanMousePath
{
    public static List<IntPoint> Generate(IntPoint from, IntPoint to, Random rng)
    {
        double dx = to.X - from.X;
        double dy = to.Y - from.Y;
        double distance = Math.Sqrt(dx * dx + dy * dy);
        if (distance < 1)
            return new List<IntPoint>();

        int n = Math.Clamp((int)Math.Round(distance / 8.0), 6, 60);
        double band = Math.Clamp(distance * 0.08, 3.0, 30.0);

        double ux = dx / distance;      // unit axis vector
        double uy = dy / distance;
        double nx = -uy;                // perpendicular (normal) to axis
        double ny = ux;

        double maxOffset = band / 2.0;
        double offset = 0.0;            // 横向漂移：低通演化（非逐点独立 → 不会锯齿）

        var pts = new List<IntPoint>(n + 2) { from };
        for (int i = 1; i <= n; i++)
        {
            double t = i / (double)(n + 1);
            double target = (rng.NextDouble() * 2.0 - 1.0) * maxOffset;
            offset = offset * 0.7 + target * 0.3;        // 低通：保留 70% + 混入 30% 新目标 → 平滑，且始终在 ±maxOffset 内
            double lat = offset * Math.Sin(Math.PI * t);  // 两端收口：出发/抵达段几乎不摆，中段才有摆动
            double px = from.X + dx * t + nx * lat;
            double py = from.Y + dy * t + ny * lat;
            pts.Add(new IntPoint((int)Math.Round(px), (int)Math.Round(py)));
        }
        pts.Add(to);
        return pts;
    }
}
