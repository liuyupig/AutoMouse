using System.Runtime.InteropServices;
using AutoMouse.Core;

namespace AutoMouse.Win32;

/// <summary>Performs concrete mouse actions via SetCursorPos + SendInput.</summary>
internal static class MouseController
{
    public static void MoveTo(int x, int y)
    {
        if (!NativeMethods.SetCursorPos(x, y))
            System.Diagnostics.Trace.WriteLine($"AutoMouse: SetCursorPos({x},{y}) failed; last error {Marshal.GetLastWin32Error()}");
    }

    public static void Click(MouseButton button, int x, int y)
    {
        if (!NativeMethods.SetCursorPos(x, y))
            System.Diagnostics.Trace.WriteLine($"AutoMouse: SetCursorPos({x},{y}) failed; last error {Marshal.GetLastWin32Error()}");
        var (down, up) = ButtonFlags(button);
        Send(down);
        Send(up);
    }

    public static void DoubleClick(int x, int y)
    {
        if (!NativeMethods.SetCursorPos(x, y))
            System.Diagnostics.Trace.WriteLine($"AutoMouse: SetCursorPos({x},{y}) failed; last error {Marshal.GetLastWin32Error()}");
        var (down, up) = ButtonFlags(MouseButton.Left);
        Send(down); Send(up); Send(down); Send(up);
    }

    public static void Drag(int fromX, int fromY, int toX, int toY)
    {
        if (!NativeMethods.SetCursorPos(fromX, fromY))
            System.Diagnostics.Trace.WriteLine($"AutoMouse: SetCursorPos({fromX},{fromY}) failed; last error {Marshal.GetLastWin32Error()}");
        Send(Win32Constants.MOUSEEVENTF_LEFTDOWN);
        if (!NativeMethods.SetCursorPos(toX, toY))
            System.Diagnostics.Trace.WriteLine($"AutoMouse: SetCursorPos({toX},{toY}) failed; last error {Marshal.GetLastWin32Error()}");
        Send(Win32Constants.MOUSEEVENTF_LEFTUP);
    }

    public static void Scroll(int x, int y, int delta)
    {
        if (!NativeMethods.SetCursorPos(x, y))
            System.Diagnostics.Trace.WriteLine($"AutoMouse: SetCursorPos({x},{y}) failed; last error {Marshal.GetLastWin32Error()}");
        Send(Win32Constants.MOUSEEVENTF_WHEEL, (uint)delta);
    }

    private static (uint down, uint up) ButtonFlags(MouseButton b) => b switch
    {
        MouseButton.Left => (Win32Constants.MOUSEEVENTF_LEFTDOWN, Win32Constants.MOUSEEVENTF_LEFTUP),
        MouseButton.Right => (Win32Constants.MOUSEEVENTF_RIGHTDOWN, Win32Constants.MOUSEEVENTF_RIGHTUP),
        _ => (Win32Constants.MOUSEEVENTF_MIDDLEDOWN, Win32Constants.MOUSEEVENTF_MIDDLEUP),
    };

    private static void Send(uint flags, uint mouseData = 0)
    {
        var input = new INPUT
        {
            type = Win32Constants.INPUT_MOUSE,
            u = new INPUTUNION
            {
                mi = new MOUSEINPUT
                {
                    dx = 0, dy = 0,
                    mouseData = mouseData,
                    dwFlags = flags,
                    time = 0,
                    dwExtraInfo = IntPtr.Zero,
                }
            }
        };
        uint sent = NativeMethods.SendInput(1, new[] { input }, Marshal.SizeOf<INPUT>());
        if (sent == 0)
            System.Diagnostics.Trace.WriteLine($"AutoMouse: SendInput returned 0 (flags=0x{flags:X}); last error {Marshal.GetLastWin32Error()}");
    }
}
