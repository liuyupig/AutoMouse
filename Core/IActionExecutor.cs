namespace AutoMouse.Core;

/// <summary>Performs a single action step. Abstracted so the player loop is unit-testable.</summary>
public interface IActionExecutor
{
    void Execute(ActionStep step);
}

public sealed record PlaybackProgress(int StepIndex, int TotalSteps, int LoopIndex);
