using AutoMouse.Core;

namespace AutoMouse.Win32;

/// <summary>Default executor backed by MouseController (SetCursorPos + SendInput).</summary>
internal sealed class Win32ActionExecutor : IActionExecutor
{
    public void Execute(ActionStep step)
    {
        switch (step.Type)
        {
            case ActionType.MouseMove:
                MouseController.MoveTo(step.X, step.Y);
                break;
            case ActionType.LeftClick:
                MouseController.Click(MouseButton.Left, step.X, step.Y);
                break;
            case ActionType.RightClick:
                MouseController.Click(MouseButton.Right, step.X, step.Y);
                break;
            case ActionType.MiddleClick:
                MouseController.Click(MouseButton.Middle, step.X, step.Y);
                break;
            case ActionType.DoubleClick:
                MouseController.DoubleClick(step.X, step.Y);
                break;
            case ActionType.Drag:
                MouseController.Drag(step.X, step.Y, step.DragEndX ?? step.X, step.DragEndY ?? step.Y);
                break;
            case ActionType.Scroll:
                MouseController.Scroll(step.X, step.Y, step.ScrollDelta ?? 0);
                break;
            case ActionType.Wait:
                break; // the delay before this step already waited
        }
    }
}
