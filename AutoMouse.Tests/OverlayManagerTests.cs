using AutoMouse.Core;
using AutoMouse.Overlay;

namespace AutoMouse.Tests;

/// <summary>OverlayManager 的纯逻辑烟雾测试。这些用例都不触达 OverlayWindow 构造（需 STA/UI 线程），
/// 仅验证"未创建窗口时"各方法的安全行为；真实的 overlay 流程由命令级测试 + 手动烟雾覆盖。</summary>
public class OverlayManagerTests
{
    [Fact]
    public void IsActive_is_false_when_never_shown()
    {
        var mgr = new OverlayManager();
        Assert.False(mgr.IsActive);
    }

    [Fact]
    public void Hide_does_not_throw_when_never_shown()
    {
        var mgr = new OverlayManager();
        mgr.Hide(); // no window yet — must be a no-op, not a NullReferenceException
    }

    [Fact]
    public void Redraw_does_not_throw_when_never_shown()
    {
        var mgr = new OverlayManager();
        mgr.Redraw();
    }

    [Fact]
    public void SuspendResume_do_not_throw_when_never_shown()
    {
        var mgr = new OverlayManager();
        mgr.SuspendRedraw();
        mgr.ResumeRedraw();
    }

    [Fact]
    public void SetTrajectory_is_noop_when_never_shown()
    {
        var mgr = new OverlayManager();
        mgr.SetTrajectory(null, Array.Empty<IntPoint>()); // no window → silently ignored
        Assert.False(mgr.IsActive);
    }

    [Fact]
    public void Dispose_is_idempotent_and_safe_before_any_show()
    {
        var mgr = new OverlayManager();
        mgr.Dispose();
        mgr.Dispose(); // second dispose must not throw
    }
}
