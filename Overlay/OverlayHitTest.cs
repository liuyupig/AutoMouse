using AutoMouse.Core;

namespace AutoMouse.Overlay;

public enum HitRegion { None, Body, CornerTL, CornerTR, CornerBL, CornerBR }

/// <summary>Pure hit-testing for the overlay editor. Corners (handle-sized squares centered on
/// each rect corner) take precedence over the body. Shared by the managed mouse handler and the
/// WM_NCHITTEST hook so they agree on what is interactive.</summary>
public static class OverlayHitTest
{
    public static HitRegion HitTest(IntRect rect, IntPoint p, int handleSize)
    {
        int h = handleSize / 2;
        if (InSquare(p, rect.X, rect.Y, h)) return HitRegion.CornerTL;
        if (InSquare(p, rect.Right, rect.Y, h)) return HitRegion.CornerTR;
        if (InSquare(p, rect.X, rect.Bottom, h)) return HitRegion.CornerBL;
        if (InSquare(p, rect.Right, rect.Bottom, h)) return HitRegion.CornerBR;
        if (rect.Contains(p)) return HitRegion.Body;
        return HitRegion.None;
    }

    private static bool InSquare(IntPoint p, int cx, int cy, int h) =>
        Math.Abs(p.X - cx) <= h && Math.Abs(p.Y - cy) <= h;
}
