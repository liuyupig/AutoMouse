// Core/MacroPlayer.cs
namespace AutoMouse.Core;

public sealed class MacroPlayer
{
    private readonly IActionExecutor _executor;
    private readonly Random _rng;
    private IntPoint _lastPoint;
    private double _speedMultiplier = 1.0;

    public MacroPlayer(IActionExecutor executor, Random? random = null)
    {
        _executor = executor;
        _rng = random ?? new Random();
    }
    public MacroPlayer() : this(new Win32.Win32ActionExecutor()) { }

    public async Task PlayAsync(MacroScript script, CancellationToken ct, IProgress<PlaybackProgress>? progress = null)
    {
        int totalLoops = script.LoopCount <= 0 ? int.MaxValue : script.LoopCount;
        int n = script.Steps.Count;
        _speedMultiplier = script.SpeedMultiplier > 0 ? script.SpeedMultiplier : 1.0;
        _lastPoint = _executor.GetCursorPosition();

        for (int loop = 0; loop < totalLoops; loop++)
        {
            for (int i = 0; i < n; i++)
            {
                ct.ThrowIfCancellationRequested();
                var step = script.Steps[i];
                progress?.Report(new PlaybackProgress(i, n, loop));

                int rawDelay = PlaybackTiming.RandomDelayMs(step, _rng);
                int wait = (int)Math.Round(rawDelay / _speedMultiplier);
                if (wait > 0) await Task.Delay(wait, ct).ConfigureAwait(false);

                ct.ThrowIfCancellationRequested();
                await PlayStepAsync(step, ct).ConfigureAwait(false);
            }
        }
    }

    private async Task PlayStepAsync(ActionStep step, CancellationToken ct)
    {
        switch (step.Type)
        {
            case ActionType.LeftClick:
                await MoveToLandingAsync(step, ct);
                _executor.SendButtonDown(MouseButton.Left);
                _executor.SendButtonUp(MouseButton.Left);
                break;
            case ActionType.RightClick:
                await MoveToLandingAsync(step, ct);
                _executor.SendButtonDown(MouseButton.Right);
                _executor.SendButtonUp(MouseButton.Right);
                break;
            case ActionType.MiddleClick:
                await MoveToLandingAsync(step, ct);
                _executor.SendButtonDown(MouseButton.Middle);
                _executor.SendButtonUp(MouseButton.Middle);
                break;
            case ActionType.DoubleClick:
                await MoveToLandingAsync(step, ct);
                _executor.SendButtonDown(MouseButton.Left);
                _executor.SendButtonUp(MouseButton.Left);
                _executor.SendButtonDown(MouseButton.Left);
                _executor.SendButtonUp(MouseButton.Left);
                break;
            case ActionType.Scroll:
                await MoveToLandingAsync(step, ct);
                _executor.SendWheel(step.ScrollDelta ?? 0);
                break;
            case ActionType.Drag:
                await PlayDragAsync(step, ct);
                break;
            case ActionType.MouseMove:
                await MoveToLandingAsync(step, ct);
                break;
            case ActionType.Wait:
                break; // delay already awaited
        }
    }

    private async Task PlayDragAsync(ActionStep step, CancellationToken ct)
    {
        var mode = step.MoveMode ?? MoveMode.Human;
        var start = SampleLanding(step.X, step.Y, step.Width, step.Height);
        var end = SampleLanding(step.DragEndX ?? step.X, step.DragEndY ?? step.Y,
                                 step.DragEndWidth, step.DragEndHeight);
        await WalkPathAsync(start, mode, ct);
        _executor.SendButtonDown(MouseButton.Left);
        await WalkPathAsync(end, mode, ct);
        _executor.SendButtonUp(MouseButton.Left);
        _lastPoint = end;
    }

    private async Task MoveToLandingAsync(ActionStep step, CancellationToken ct)
    {
        var landing = SampleLanding(step.X, step.Y, step.Width, step.Height);
        await WalkPathAsync(landing, step.MoveMode ?? MoveMode.Human, ct);
        _lastPoint = landing;
    }

    private async Task WalkPathAsync(IntPoint to, MoveMode mode, CancellationToken ct)
    {
        var path = mode == MoveMode.Straight
            ? StraightPath.Generate(_lastPoint, to)
            : HumanMousePath.Generate(_lastPoint, to, _rng);
        if (path.Count <= 1) { _executor.MoveTo(to.X, to.Y); _lastPoint = to; return; }

        int totalMs = MoveTiming.DurationMs(Distance(_lastPoint, to), _speedMultiplier);
        int[] delays = PlaybackTiming.Distribute(totalMs, path.Count - 1);
        for (int i = 1; i < path.Count; i++)
        {
            ct.ThrowIfCancellationRequested();
            _executor.MoveTo(path[i].X, path[i].Y);
            _lastPoint = path[i];
            if (delays[i - 1] > 0) await Task.Delay(delays[i - 1], ct).ConfigureAwait(false);
        }
        _executor.MoveTo(to.X, to.Y); // guarantee exact endpoint
        _lastPoint = to;
    }

    private IntPoint SampleLanding(int x, int y, int? w, int? h)
    {
        int width = w ?? 0, height = h ?? 0;
        if (width <= 0 || height <= 0) return new IntPoint(x, y);
        return new IntRect(x, y, width, height).RandomPoint(_rng);
    }

    private static double Distance(IntPoint a, IntPoint b)
    {
        double dx = a.X - b.X, dy = a.Y - b.Y;
        return Math.Sqrt(dx * dx + dy * dy);
    }
}
