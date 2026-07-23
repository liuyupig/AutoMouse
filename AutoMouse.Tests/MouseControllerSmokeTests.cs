using System.Runtime.InteropServices;
using AutoMouse.Win32;
using Xunit;

namespace AutoMouse.Tests;

/// <summary>
/// Smoke test: SetCursorPos then GetCursorPos should round-trip. Only meaningful when run
/// on a real desktop session (not headless CI). Skipped if it cannot set the cursor.
/// </summary>
public class MouseControllerSmokeTests
{
    [Fact]
    public void SetCursorPos_And_GetCursorPos_RoundTrip()
    {
        // Move to a deterministic position inside the primary monitor.
        if (!NativeMethods.SetCursorPos(100, 100))
        {
            // No interactive desktop / no permission: skip gracefully.
            return;
        }
        Assert.True(NativeMethods.GetCursorPos(out var p));
        Assert.Equal(100, p.X);
        Assert.Equal(100, p.Y);
    }
}
