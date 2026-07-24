namespace AutoMouse.Core;

public readonly record struct IntPoint(int X, int Y);

public readonly record struct IntRect(int X, int Y, int Width, int Height)
{
    public int Right => X + Width;
    public int Bottom => Y + Height;
    public IntPoint Center => new(X + Width / 2, Y + Height / 2);

    public bool Contains(IntPoint p) =>
        p.X >= X && p.X <= Right && p.Y >= Y && p.Y <= Bottom;

    /// <summary>Uniformly random point within the rect (inclusive). Zero-size → origin point.</summary>
    public IntPoint RandomPoint(Random rng)
    {
        if (Width <= 0 || Height <= 0) return new IntPoint(X, Y);
        return new IntPoint(X + rng.Next(Width + 1), Y + rng.Next(Height + 1));
    }
}
