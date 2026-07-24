namespace AutoMouse.Core;

/// <summary>
/// Generates a human-like cursor path between two points: the straight line is treated as a
/// "tube" (oriented rectangle) of width = band; interior waypoints advance monotonically along
/// the axis and take an independent uniform-random lateral offset within [-band/2, band/2].
/// Endpoints are exact. Pure function; inject Random for deterministic tests.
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
        double band = Math.Clamp(distance * 0.12, 4.0, 60.0);

        double ux = dx / distance;      // unit axis vector
        double uy = dy / distance;
        double nx = -uy;                // perpendicular (normal) to axis
        double ny = ux;

        var pts = new List<IntPoint>(n + 2) { from };
        for (int i = 1; i <= n; i++)
        {
            double t = i / (double)(n + 1);
            double baseX = from.X + dx * t;
            double baseY = from.Y + dy * t;
            double offset = (rng.NextDouble() * 2.0 - 1.0) * (band / 2.0); // [-band/2, band/2]
            double px = baseX + nx * offset;
            double py = baseY + ny * offset;
            pts.Add(new IntPoint((int)Math.Round(px), (int)Math.Round(py)));
        }
        pts.Add(to);
        return pts;
    }
}