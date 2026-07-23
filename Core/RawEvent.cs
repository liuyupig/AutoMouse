namespace AutoMouse.Core;

public enum RawEventType
{
    MouseMove,
    LeftDown,
    LeftUp,
    RightDown,
    RightUp,
    MiddleDown,
    MiddleUp,
    Wheel,
}

/// <summary>A raw low-level mouse-hook event captured by the recorder.</summary>
public sealed record RawEvent(RawEventType Type, int X, int Y, int ScrollDelta, long TimestampMs);
