using AutoMouse.Win32;

namespace AutoMouse.Core;

/// <summary>Pure mapping from a low-level-hook window message to a RawEvent.</summary>
public static class MouseMessageTranslator
{
    public static (RawEventType? Type, int ScrollDelta) Translate(int msg, uint mouseData)
    {
        return msg switch
        {
            Win32Constants.WM_MOUSEMOVE => (RawEventType.MouseMove, 0),
            Win32Constants.WM_LBUTTONDOWN => (RawEventType.LeftDown, 0),
            Win32Constants.WM_LBUTTONUP => (RawEventType.LeftUp, 0),
            Win32Constants.WM_RBUTTONDOWN => (RawEventType.RightDown, 0),
            Win32Constants.WM_RBUTTONUP => (RawEventType.RightUp, 0),
            Win32Constants.WM_MBUTTONDOWN => (RawEventType.MiddleDown, 0),
            Win32Constants.WM_MBUTTONUP => (RawEventType.MiddleUp, 0),
            Win32Constants.WM_MOUSEWHEEL => (RawEventType.Wheel, (short)((mouseData >> 16) & 0xFFFF)),
            _ => (null, 0),
        };
    }
}
