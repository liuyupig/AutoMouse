namespace AutoMouse.Core;

/// <summary>Builds a preview of the playback cursor path by stitching per-step Human/Straight
/// paths between consecutive anchor points. Wait steps don't move and are skipped.</summary>
public static class PlaybackPath
{
    public static List<IntPoint> Generate(IEnumerable<ActionStep> steps, Random rng)
    {
        var path = new List<IntPoint>();
        IntPoint? prev = null;
        foreach (var s in steps)
        {
            if (s.Type == ActionType.Wait) continue;
            var to = s.LandingPoint(rng); // 与 MacroPlayer 同一落点逻辑：框内随机/无框精确点，不再恒取左上角
            if (prev is { } from)
            {
                var seg = s.MoveMode == MoveMode.Straight
                    ? StraightPath.Generate(from, to)
                    : HumanMousePath.Generate(from, to, rng);
                AddSegment(path, seg);
            }
            else
            {
                path.Add(to);
            }
            prev = to;
        }
        return path;
    }

    private static void AddSegment(List<IntPoint> path, List<IntPoint> seg)
    {
        if (seg.Count == 0) return;
        // Skip the duplicate endpoint shared with the previous segment.
        int start = path.Count > 0 && path[^1] == seg[0] ? 1 : 0;
        for (int i = start; i < seg.Count; i++) path.Add(seg[i]);
    }
}
