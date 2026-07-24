using AutoMouse.Core;
using Xunit;

public class GeometryTests
{
    [Fact]
    public void Rect_Derives_Right_Bottom_Center()
    {
        var r = new IntRect(10, 20, 24, 40);
        Assert.Equal(34, r.Right);
        Assert.Equal(60, r.Bottom);
        Assert.Equal(new IntPoint(22, 40), r.Center);
    }

    [Fact]
    public void Contains_Is_Inclusive_On_All_Edges()
    {
        var r = new IntRect(0, 0, 10, 10);
        Assert.True(r.Contains(new IntPoint(0, 0)));
        Assert.True(r.Contains(new IntPoint(10, 10)));
        Assert.False(r.Contains(new IntPoint(11, 5)));
        Assert.False(r.Contains(new IntPoint(5, 11)));
    }

    [Fact]
    public void RandomPoint_Stays_Inside_Rect()
    {
        var r = new IntRect(100, 200, 30, 40);
        var rng = new Random(1);
        for (int i = 0; i < 1000; i++)
            Assert.True(r.Contains(r.RandomPoint(rng)));
    }

    [Fact]
    public void RandomPoint_Of_Zero_Size_Rect_Is_The_Origin_Point()
    {
        var r = new IntRect(7, 9, 0, 0);
        Assert.Equal(new IntPoint(7, 9), r.RandomPoint(new Random(1)));
    }
}
