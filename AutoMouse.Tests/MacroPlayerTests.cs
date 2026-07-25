// AutoMouse.Tests/MacroPlayerTests.cs
using AutoMouse.Core;
using Xunit;

namespace AutoMouse.Tests;

internal sealed class FakeExecutor : IActionExecutor
{
    public abstract record Call
    {
        public sealed record Query : Call;
        public sealed record Move(int X, int Y) : Call;
        public sealed record Down(MouseButton Button) : Call;
        public sealed record Up(MouseButton Button) : Call;
        public sealed record Wheel(int Delta) : Call;
    }

    public List<Call> Calls { get; } = new();
    public IntPoint Pos { get; set; } = new(0, 0);

    public IntPoint GetCursorPosition() { Calls.Add(new Call.Query()); return Pos; }
    public void MoveTo(int x, int y) { Calls.Add(new Call.Move(x, y)); Pos = new IntPoint(x, y); }
    public void SendButtonDown(MouseButton b) => Calls.Add(new Call.Down(b));
    public void SendButtonUp(MouseButton b) => Calls.Add(new Call.Up(b));
    public void SendWheel(int delta) => Calls.Add(new Call.Wheel(delta));
}

public class MacroPlayerTests
{
    // Point click at (x,x) — null rect ⇒ exact landing.
    private static ActionStep Click(int x, int delay = 0) =>
        new(ActionType.LeftClick, x, x, MouseButton.Left, null, null, null, delay);

    // Rectangular click target: top-left (x,y), size s×s.
    private static ActionStep RectClick(int x, int y, int s, int delay = 0) =>
        new(ActionType.LeftClick, x, y, MouseButton.Left, null, null, null, delay, width: s, height: s);

    private static ActionStep Drag(int x1, int y1, int x2, int y2) =>
        new(ActionType.Drag, x1, y1, MouseButton.Left, null, x2, y2, 0,
            width: 20, height: 20, dragEndWidth: 20, dragEndHeight: 20);

    private static MacroScript Script(int loop, params ActionStep[] steps) =>
        new() { LoopCount = loop, SpeedMultiplier = 1.0, Steps = steps.ToList() };

    private static List<FakeExecutor.Call.Move> Moves(FakeExecutor e) =>
        e.Calls.OfType<FakeExecutor.Call.Move>().ToList();

    [Fact]
    public async Task Click_Lands_At_Exact_Point_When_No_Rect()
    {
        var e = new FakeExecutor();
        await new MacroPlayer(e, new Random(1)).PlayAsync(Script(1, Click(50)), CancellationToken.None);
        Assert.Contains(new FakeExecutor.Call.Move(50, 50), e.Calls);
        // exactly one down/up pair
        Assert.Single(e.Calls.OfType<FakeExecutor.Call.Down>());
        Assert.Single(e.Calls.OfType<FakeExecutor.Call.Up>());
    }

    [Fact]
    public async Task Click_Landing_Falls_Inside_The_Target_Rect()
    {
        var e = new FakeExecutor();
        // rect top-left (100,100), size 30×30 → landing must be in [100,130]×[100,130]
        await new MacroPlayer(e, new Random(1)).PlayAsync(Script(1, RectClick(100, 100, 30)), CancellationToken.None);
        var lastMove = Moves(e)[^1];
        Assert.InRange(lastMove.X, 100, 130);
        Assert.InRange(lastMove.Y, 100, 130);
    }

    [Fact]
    public async Task Landing_Differs_Across_Loops_For_Same_Rect_Step()
    {
        var e = new FakeExecutor();
        await new MacroPlayer(e, new Random(1)).PlayAsync(Script(3, RectClick(100, 100, 40)), CancellationToken.None);
        // Three loops → three landings (last Move before each Down). At least two should differ.
        var downs = e.Calls.OfType<FakeExecutor.Call.Down>().ToList();
        Assert.Equal(3, downs.Count);
        var landings = new List<IntPoint>();
        for (int i = 1; i < e.Calls.Count; i++)
            if (e.Calls[i] is FakeExecutor.Call.Down && e.Calls[i - 1] is FakeExecutor.Call.Move m)
                landings.Add(new IntPoint(m.X, m.Y));
        Assert.True(landings.Distinct().Count() >= 2);
    }

    [Fact]
    public async Task Cancellation_Mid_Playback_Throws_OperationCanceled()
    {
        var e = new FakeExecutor();
        var player = new MacroPlayer(e, new Random(1));
        var cts = new CancellationTokenSource();
        // delay keeps each loop bounded; cancel shortly after start.
        var play = player.PlayAsync(Script(0, RectClick(100, 100, 40, delay: 5)), cts.Token); // 0 = infinite
        await Task.Delay(150);
        cts.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => play);
        Assert.NotEmpty(e.Calls); // at least one move happened
    }

    [Fact]
    public async Task Drag_Moves_To_Start_Down_Walks_To_End_Up()
    {
        var e = new FakeExecutor();
        await new MacroPlayer(e, new Random(1)).PlayAsync(Script(1, Drag(10, 10, 300, 300)), CancellationToken.None);

        var down = Assert.Single(e.Calls.OfType<FakeExecutor.Call.Down>());
        Assert.Equal(MouseButton.Left, down.Button);
        var up = Assert.Single(e.Calls.OfType<FakeExecutor.Call.Up>());

        // Down must happen at a point inside the START rect (10..30), Up inside the END rect (300..320).
        int downIdx = e.Calls.IndexOf(down);
        int upIdx = e.Calls.IndexOf(up);
        var downAt = (FakeExecutor.Call.Move)e.Calls[downIdx - 1];
        var upAt = (FakeExecutor.Call.Move)e.Calls[upIdx - 1];
        Assert.InRange(downAt.X, 10, 30);
        Assert.InRange(upAt.X, 300, 320);
        Assert.True(upIdx > downIdx);
    }

    [Fact]
    public async Task DoubleClick_Produces_Two_Down_Up_Pairs()
    {
        var step = new ActionStep(ActionType.DoubleClick, 10, 10, MouseButton.Left, null, null, null, 0);
        var e = new FakeExecutor();
        await new MacroPlayer(e, new Random(1)).PlayAsync(Script(1, step), CancellationToken.None);
        Assert.Equal(2, e.Calls.OfType<FakeExecutor.Call.Down>().Count());
        Assert.Equal(2, e.Calls.OfType<FakeExecutor.Call.Up>().Count());
    }

    [Fact]
    public async Task Legacy_MouseMove_Only_Moves_No_Click()
    {
        var step = new ActionStep(ActionType.MouseMove, 100, 100, null, null, null, null, 0);
        var e = new FakeExecutor();
        await new MacroPlayer(e, new Random(1)).PlayAsync(Script(1, step), CancellationToken.None);
        Assert.NotEmpty(Moves(e));
        Assert.Empty(e.Calls.OfType<FakeExecutor.Call.Down>());
        Assert.Empty(e.Calls.OfType<FakeExecutor.Call.Up>());
    }

    [Fact]
    public async Task Scroll_MoveTo_Then_Wheel_At_Landing()
    {
        var step = new ActionStep(ActionType.Scroll, 50, 60, null, 120, null, null, 0, width: 10, height: 10);
        var e = new FakeExecutor();
        await new MacroPlayer(e, new Random(1)).PlayAsync(Script(1, step), CancellationToken.None);
        var w = Assert.Single(e.Calls.OfType<FakeExecutor.Call.Wheel>());
        Assert.Equal(120, w.Delta);
        var idx = e.Calls.IndexOf(w);
        var at = (FakeExecutor.Call.Move)e.Calls[idx - 1];
        Assert.InRange(at.X, 50, 60);
    }

    [Fact]
    public async Task Pre_Cancelled_Token_Throws_And_Executes_Nothing()
    {
        var e = new FakeExecutor();
        var cts = new CancellationTokenSource(); cts.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => new MacroPlayer(e, new Random(1)).PlayAsync(Script(1, Click(50)), cts.Token));
        Assert.Empty(e.Calls.OfType<FakeExecutor.Call.Down>());
    }

    private sealed class InlineProgress<T> : IProgress<T>
    {
        private readonly Action<T> _a;
        public InlineProgress(Action<T> a) => _a = a;
        public void Report(T v) => _a(v);
    }

    [Fact]
    public async Task Reports_Progress_For_Each_Step()
    {
        var e = new FakeExecutor();
        var reports = new List<PlaybackProgress>();
        IProgress<PlaybackProgress> p = new InlineProgress<PlaybackProgress>(reports.Add);
        await new MacroPlayer(e, new Random(1)).PlayAsync(Script(1, Click(1), Click(2)), CancellationToken.None, p);
        Assert.Equal(2, reports.Count);
        Assert.Equal(0, reports[0].StepIndex);
    }

    [Fact]
    public async Task Straight_MoveMode_Produces_Collinear_Waypoints()
    {
        var e = new FakeExecutor { Pos = new IntPoint(0, 100) };   // start on the line y=100
        var step = new ActionStep(ActionType.LeftClick, 300, 100, MouseButton.Left, null, null, null, 0)
            { MoveMode = MoveMode.Straight };
        await new MacroPlayer(e, new Random(1)).PlayAsync(
            new MacroScript { LoopCount = 1, SpeedMultiplier = 1.0, Steps = new() { step } },
            CancellationToken.None);
        // every Move waypoint lies on y=100 (no lateral jitter)
        Assert.All(e.Calls.OfType<FakeExecutor.Call.Move>(), m => Assert.Equal(100, m.Y));
    }
}
