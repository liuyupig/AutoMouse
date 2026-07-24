using System.Runtime.InteropServices;
using AutoMouse.Core;

namespace AutoMouse.Win32;

/// <summary>Concrete mouse primitives via SetCursorPos + SendInput.</summary>
internal static class MouseController
{
    public static void MoveTo(int x, int y)
    {
        if (!NativeMethods.SetCursorPos(x, y))
            System.Diagnostics.Trace.WriteLine($"AutoMouse: SetCursorPos({x},{y}) failed; last error {Marshal.GetLastWin32Error()}");
    }

    public static void SendDown(MouseButton b) => Send(DownFlag(b));
    public static void SendUp(MouseButton b) => Send(UpFlag(b));
    public static void SendWheel(int delta) => Send(Win32Constants.MOUSEEVENTF_WHEEL, (uint)delta);

    private static uint DownFlag(MouseButton b) => b switch
    {
        MouseButton.Left => Win32Constants.MOUSEEVENTF_LEFTDOWN,
        MouseButton.Right => Win32Constants.MOUSEEVENTF_RIGHTDOWN,
        _ => Win32Constants.MOUSEEVENTF_MIDDLEDOWN,
    };
    private static uint UpFlag(MouseButton b) => b switch
    {
        MouseButton.Left => Win32Constants.MOUSEEVENTF_LEFTUP,
        MouseButton.Right => Win32Constants.MOUSEEVENTF_RIGHTUP,
        _ => Win32Constants.MOUSEEVENTF_MIDDLEUP,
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
                    dx = 0, dy = 0, mouseData = mouseData, dwFlags = flags,
                    time = 0, dwExtraInfo = IntPtr.Zero,
                }
            }
        };
        uint sent = NativeMethods.SendInput(1, new[] { input }, Marshal.SizeOf<INPUT>());
        if (sent == 0)
            System.Diagnostics.Trace.WriteLine($"AutoMouse: SendInput returned 0 (flags=0x{flags:X}); last error {Marshal.GetLastWin32Error()}");
    }
}
