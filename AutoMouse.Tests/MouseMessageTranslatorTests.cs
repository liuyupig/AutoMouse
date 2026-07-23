using AutoMouse.Core;
using AutoMouse.Win32;
using Xunit;

namespace AutoMouse.Tests;

public class MouseMessageTranslatorTests
{
    [Theory]
    [InlineData(Win32Constants.WM_MOUSEMOVE, RawEventType.MouseMove)]
    [InlineData(Win32Constants.WM_LBUTTONDOWN, RawEventType.LeftDown)]
    [InlineData(Win32Constants.WM_LBUTTONUP, RawEventType.LeftUp)]
    [InlineData(Win32Constants.WM_RBUTTONDOWN, RawEventType.RightDown)]
    [InlineData(Win32Constants.WM_RBUTTONUP, RawEventType.RightUp)]
    [InlineData(Win32Constants.WM_MBUTTONDOWN, RawEventType.MiddleDown)]
    [InlineData(Win32Constants.WM_MBUTTONUP, RawEventType.MiddleUp)]
    public void Maps_Window_Messages_To_RawEventTypes(int msg, RawEventType expected)
    {
        var (type, _) = MouseMessageTranslator.Translate(msg, 0);
        Assert.Equal(expected, type);
    }

    [Fact]
    public void Wheel_Delta_Read_From_High_Word()
    {
        // mouseData high word = 120 (one notch up): 120 << 16 = 0x00780000
        uint mouseData = (uint)120 << 16;
        var (type, delta) = MouseMessageTranslator.Translate(Win32Constants.WM_MOUSEWHEEL, mouseData);
        Assert.Equal(RawEventType.Wheel, type);
        Assert.Equal(120, delta);
    }

    [Fact]
    public void Negative_Wheel_Delta_Is_Signed()
    {
        // high word 0xFF88 as int16 = -120
        // NOTE: brief had (uint)(unchecked((short)-120)) which raises CS0221 because the
        // uint cast sits outside the unchecked context; unwrap so unchecked covers the cast.
        uint mouseData = unchecked((uint)(short)-120) << 16;
        var (_, delta) = MouseMessageTranslator.Translate(Win32Constants.WM_MOUSEWHEEL, mouseData);
        Assert.Equal(-120, delta);
    }

    [Fact]
    public void Unknown_Message_Returns_Null()
    {
        var (type, _) = MouseMessageTranslator.Translate(0x9999, 0);
        Assert.Null(type);
    }
}
