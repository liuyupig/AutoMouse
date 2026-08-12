using AutoMouse.Core;

namespace AutoMouse.ViewModels;

/// <summary>overlay 委托层：view 调用的公共方法（签名不变，view 无需改动）+ overlay 拖拽编辑回调。
/// 全屏 overlay 的"怎么画"细节（DrawHandles/HighlightStep/SetTrajectory 的组合）已下沉到 OverlayManager。</summary>
public partial class MainViewModel
{
    /// <summary>Show the recording overlay (anchors + connectors) for the Record page. During
    /// recording the overlay stays visible even before the first click (anchors appear live);
    /// otherwise, when there's no current recording, hide any overlay left over from the Play page.</summary>
    public void ShowRecordingOverlay()
    {
        bool empty = RecordingOperation is null || RecordingOperation.Steps.Count == 0;
        if (empty && State != AppState.Recording)
        {
            _overlays.Hide();
            return;
        }
        _overlays.ShowRecording(RecordingOperation?.Steps, RefreshEditedStep);
    }

    /// <summary>Hide the trajectory overlay when the user presses Esc on the main window.</summary>
    public void HideTrajectoryOverlay() => _overlays.Hide();

    /// <summary>True when the overlay window itself is active (e.g. user clicked an anchor to drag it). Used to keep it open across focus changes.</summary>
    public bool IsOverlayActive() => _overlays.IsActive;

    // Nudge the DataGrid: ActionStep isn't INPC, so re-assign the edited step at index to force a row refresh.
    private void RefreshEditedStep(int index)
    {
        var steps = SelectedOperation?.Steps;
        if (steps is not null && index >= 0 && index < steps.Count) steps[index] = steps[index];
        // 松手即落盘：拖拽改了锚点大小/位置（OverlayWindow.OnMouseUp 触发本回调），写回该操作文件。
        AutoSaveEditedOperation(SelectedOperation);
    }
}
