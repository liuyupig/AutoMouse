using AutoMouse.Core;
using AutoMouse.Overlay;
using Xunit;

public class OverlayHitTestTests
{
    private static readonly IntRect R = new(100, 100, 200, 150); // corners at (100,100),(300,100),(100,250),(300,250)
    private const int H = 10;

    [Fact]
    public void Point_Outside_Returns_None()
    {
        Assert.Equal(HitRegion.None, OverlayHitTest.HitTest(R, new IntPoint(50, 50), H));
        Assert.Equal(HitRegion.None, OverlayHitTest.HitTest(R, new IntPoint(400, 400), H));
    }

    [Fact]
    public void Interior_Point_Returns_Body()
    {
        Assert.Equal(HitRegion.Body, OverlayHitTest.HitTest(R, new IntPoint(200, 175), H));
    }

    [Theory]
    [InlineData(100, 100, HitRegion.CornerTL)]
    [InlineData(300, 100, HitRegion.CornerTR)]
    [InlineData(100, 250, HitRegion.CornerBL)]
    [InlineData(300, 250, HitRegion.CornerBR)]
    public void Corner_Points_Hit_Their_Handles(int x, int y, HitRegion expected)
    {
        Assert.Equal(expected, OverlayHitTest.HitTest(R, new IntPoint(x, y), H));
    }

    [Fact]
    public void Corner_Handles_Take_Precedence_Over_Body_At_Overlap()
    {
        // A point slightly inside the top-left corner but within the handle square should be a corner.
        Assert.Equal(HitRegion.CornerTL, OverlayHitTest.HitTest(R, new IntPoint(104, 104), H));
    }
}
