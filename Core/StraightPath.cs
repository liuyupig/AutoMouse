namespace AutoMouse.Core;

/// <summary>
/// Linear-interpolation path: waypoints evenly sampled along the straight line from→to,
/// same sampling density as HumanMousePath but with NO lateral offset. Pure function.
/// </summary>
public static class StraightPath
{
    public static List<IntPoint> Generate(IntPoint from, IntPoint to)
    {
        double dx = to.X - from.X;
        double dy = to.Y - from.Y;
        double distance = Math.Sqrt(dx * dx + dy * dy);
        if (distance < 1)
            return new List<IntPoint>();

        int n = Math.Clamp((int)Math.Round(distance / 8.0), 6, 60);
        var pts = new List<IntPoint>(n + 2) { from };
        for (int i = 1; i <= n; i++)
        {
            double t = i / (double)(n + 1);
            pts.Add(new IntPoint((int)Math.Round(from.X + dx * t), (int)Math.Round(from.Y + dy * t)));
        }
        pts.Add(to);
        return pts;
    }
}
