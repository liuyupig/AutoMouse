namespace AutoMouse.Core;

/// <summary>Dumb primitive executor. The player composes paths & actions from these so it stays unit-testable.</summary>
public interface IActionExecutor
{
    IntPoint GetCursorPosition();
    void MoveTo(int x, int y);             // one SetCursorPos waypoint (assumes caller plans the path)
    void SendButtonDown(MouseButton button); // SendInput down at current cursor pos
    void SendButtonUp(MouseButton button);   // SendInput up
    void SendWheel(int delta);               // SendInput wheel at current cursor pos
}

public sealed record PlaybackProgress(int StepIndex, int TotalSteps, int LoopIndex);
