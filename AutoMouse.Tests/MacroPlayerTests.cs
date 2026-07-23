using AutoMouse.Core;
using Xunit;

namespace AutoMouse.Tests;

/// <summary>Fake executor that records the steps it was asked to perform.</summary>
internal sealed class FakeExecutor : IActionExecutor
{
    public List<ActionStep> Executed { get; } = new();
    public void Execute(ActionStep step) => Executed.Add(step);
}

public class MacroPlayerTests
{
    private static ActionStep Click(int x, int delay = 0) =>
        new(ActionType.LeftClick, x, x, MouseButton.Left, null, null, null, delay);

    private static MacroScript Script(int loop, params ActionStep[] steps) =>
        new() { LoopCount = loop, SpeedMultiplier = 1.0, Steps = steps.ToList() };

    [Fact]
    public async Task Plays_All_Steps_In_Order()
    {
        var exec = new FakeExecutor();
        var player = new MacroPlayer(exec);
        await player.PlayAsync(Script(1, Click(1), Click(2), Click(3)), CancellationToken.None);
        Assert.Equal(new[] { 1, 2, 3 }, exec.Executed.Select(s => s.X).ToArray());
    }

    [Fact]
    public async Task Loops_The_Step_Sequence()
    {
        var exec = new FakeExecutor();
        var player = new MacroPlayer(exec);
        await player.PlayAsync(Script(2, Click(1), Click(2)), CancellationToken.None);
        Assert.Equal(new[] { 1, 2, 1, 2 }, exec.Executed.Select(s => s.X).ToArray());
    }

    [Fact]
    public async Task Pre_Cancelled_Token_Throws_And_Executes_Nothing()
    {
        var exec = new FakeExecutor();
        var player = new MacroPlayer(exec);
        var cts = new CancellationTokenSource();
        cts.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => player.PlayAsync(Script(1, Click(1)), cts.Token));
        Assert.Empty(exec.Executed);
    }

    [Fact]
    public async Task Reports_Progress_For_Each_Step()
    {
        var exec = new FakeExecutor();
        var player = new MacroPlayer(exec);
        var reports = new List<PlaybackProgress>();
        // Deterministic IProgress (synchronous Report) — avoids Progress<T>'s
        // thread-pool indirection which would make this test flaky.
        IProgress<PlaybackProgress> progress = new InlineProgress<PlaybackProgress>(reports.Add);
        await player.PlayAsync(Script(1, Click(1), Click(2)), CancellationToken.None, progress);
        Assert.Equal(2, reports.Count);
        Assert.Equal(0, reports[0].StepIndex);
        Assert.Equal(1, reports[1].StepIndex);
        Assert.Equal(2, reports[0].TotalSteps);
    }

    [Fact]
    public async Task Infinite_Loop_Stops_On_Cancellation()
    {
        var exec = new FakeExecutor();
        var player = new MacroPlayer(exec);
        var cts = new CancellationTokenSource();
        // delay=5 keeps the loop bounded (a delay-0 step would busy-spin millions of times).
        var play = player.PlayAsync(Script(0, Click(1, delay: 5)), cts.Token); // 0 = infinite
        await Task.Delay(120);
        cts.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => play);
        Assert.NotEmpty(exec.Executed); // at least one loop ran
    }

    private sealed class InlineProgress<T> : IProgress<T>
    {
        private readonly Action<T> _action;
        public InlineProgress(Action<T> action) => _action = action;
        public void Report(T value) => _action(value);
    }
}
