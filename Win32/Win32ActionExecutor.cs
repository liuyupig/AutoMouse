using AutoMouse.Core;

namespace AutoMouse.Win32;

internal sealed class Win32ActionExecutor : IActionExecutor
{
    public IntPoint GetCursorPosition()
    {
        NativeMethods.GetCursorPos(out var p);
        return new IntPoint(p.X, p.Y);
    }
    public void MoveTo(int x, int y) => MouseController.MoveTo(x, y);
    public void SendButtonDown(MouseButton b) => MouseController.SendDown(b);
    public void SendButtonUp(MouseButton b) => MouseController.SendUp(b);
    public void SendWheel(int delta) => MouseController.SendWheel(delta);
}
