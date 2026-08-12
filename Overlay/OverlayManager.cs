using System.Collections.ObjectModel;
using AutoMouse.Core;

namespace AutoMouse.Overlay;

/// <summary>封装全屏 overlay 窗口的生命周期与绘制状态。MainViewModel 只通过意图 API 调用，
/// 不再直接拼 DrawHandles/HighlightStep/SetTrajectory 的临时组合——那些"怎么画"的细节收敛在此。
/// 行为与原 MainViewModel 内联实现一一对应（懒创建、失败回退 null、DrawHandles 默认 true）。</summary>
public sealed class OverlayManager : IDisposable
{
    private OverlayWindow? _overlay;

    public bool IsActive => _overlay is { IsActive: true };

    /// <summary>编辑/播放页：绑定某操作的步骤，开启拖拽手柄。steps 为 null 则不显示。
    /// window 创建失败（如非 STA 的测试线程）由 BindAndShow 安全吞掉并返回 false，调用方据此跳过后续绘制。</summary>
    public bool ShowEdit(ObservableCollection<ActionStep>? steps, Action<int> onStepEdited)
        => BindAndShow(steps, onStepEdited, static o => o.DrawHandles = true);

    /// <summary>录制页：绑定当前录制步骤，关手柄、清选中环/轨迹（更快重绘）。steps 为 null 则不显示。</summary>
    public bool ShowRecording(ObservableCollection<ActionStep>? steps, Action<int> onStepEdited)
        => BindAndShow(steps, onStepEdited, static o =>
        {
            o.DrawHandles = false;
            o.HighlightStep = null;
            o.SetTrajectory(Array.Empty<IntPoint>());
        });

    /// <summary>设置播放页轨迹预览 + 高亮节点（在 ShowEdit 之后调用）。</summary>
    public void SetTrajectory(ActionStep? highlight, IReadOnlyList<IntPoint> pts)
    {
        if (_overlay is null) return;
        _overlay.HighlightStep = highlight;
        _overlay.SetTrajectory(pts);
    }

    public void SuspendRedraw() => _overlay?.SuspendRedraw();
    public void ResumeRedraw() => _overlay?.ResumeRedraw();

    /// <summary>强制重绘（重排步骤后刷新连接线）。HighlightStep 的 setter 恒触发 Redraw。</summary>
    public void Redraw()
    {
        if (_overlay is { IsVisible: true })
            _overlay.HighlightStep = _overlay.HighlightStep;
    }

    public void Hide()
    {
        if (_overlay is { IsVisible: true }) _overlay.Hide();
    }

    private void Ensure() => _overlay ??= new OverlayWindow();

    private bool BindAndShow(ObservableCollection<ActionStep>? steps, Action<int> onStepEdited, Action<OverlayWindow>? configure = null)
    {
        if (steps is null) return false;
        try
        {
            Ensure();                       // window 创建可能抛（非 STA 等），必须在 try 内，否则泄漏到调用方
            configure?.Invoke(_overlay!);   // ShowEdit/ShowRecording 的差异化配置（DrawHandles 等），均在 Bind 之前
            _overlay!.Bind(steps, onStepEdited);
            if (!_overlay.IsVisible) _overlay.Show();
            return true;
        }
        catch (Exception ex)
        {
            System.Diagnostics.Trace.WriteLine($"AutoMouse: overlay failed: {ex}");
            _overlay = null;
            return false;
        }
    }

    public void Dispose()
    {
        if (_overlay is not null)
        {
            _overlay.Close();
            _overlay = null;
        }
    }
}
