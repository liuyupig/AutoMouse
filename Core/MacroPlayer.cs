namespace AutoMouse.Core;

public sealed class MacroPlayer
{
    private readonly IActionExecutor _executor;

    public MacroPlayer(IActionExecutor executor) => _executor = executor;
    public MacroPlayer() : this(new Win32.Win32ActionExecutor()) { }

    public async Task PlayAsync(MacroScript script, CancellationToken ct, IProgress<PlaybackProgress>? progress = null)
    {
        int totalLoops = script.LoopCount <= 0 ? int.MaxValue : script.LoopCount;
        int n = script.Steps.Count;

        for (int loop = 0; loop < totalLoops; loop++)
        {
            for (int i = 0; i < n; i++)
            {
                ct.ThrowIfCancellationRequested();
                var step = script.Steps[i];
                progress?.Report(new PlaybackProgress(i, n, loop));

                int wait = PlaybackTiming.ActualDelayMs(step, script.SpeedMultiplier);
                if (wait > 0)
                    await Task.Delay(wait, ct).ConfigureAwait(false);

                ct.ThrowIfCancellationRequested();
                _executor.Execute(step);
            }
        }
    }
}
