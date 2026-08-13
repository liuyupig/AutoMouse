using System.Collections.Generic;
using System.ComponentModel;
using AutoMouse.Core;
using AutoMouse.Localization;
using CommunityToolkit.Mvvm.Input;

namespace AutoMouse.ViewModels;

/// <summary>录制：开始/暂停/停止录制、清空、删除节点、录制页节点排序，以及录制回调刷新。</summary>
public partial class MainViewModel
{
    private void OnStepsChanged(IReadOnlyList<StepChange> changes)
    {
        var list = RecordingOperation?.Steps;
        if (list is null) return;
        // Incremental: append each newly captured step, or rewrite the last step when a click merges
        // into a double-click. We never Clear+rebuild, so edits made during a pause (move/delete) are
        // preserved across resume and stop.
        foreach (var c in changes)
        {
            if (c.Kind == ChangeKind.Append) list.Add(c.Step);
            else if (list.Count > 0) list[list.Count - 1] = c.Step;
            else list.Add(c.Step);
        }
        Status = State switch
        {
            AppState.Recording => Loc.T("status.recording", list.Count),
            AppState.Paused => Loc.T("status.paused", list.Count),
            _ => Loc.T("status.recorded", list.Count),
        };
    }

    [RelayCommand(CanExecute = nameof(CanPause))]
    private void TogglePause()
    {
        if (State == AppState.Recording)
        {
            _recorder.Pause();
            State = AppState.Paused;
            Status = Loc.T("status.pausedHint");
        }
        else if (State == AppState.Paused)
        {
            _recorder.Resume();
            State = AppState.Recording;
            Status = Loc.T("status.recordingHint");
        }
    }
    private bool CanPause() => State == AppState.Recording || State == AppState.Paused;

    [RelayCommand(CanExecute = nameof(CanStopRecord))]
    private void StopRecord()
    {
        // No Resume/flush: InputRecorder.Stop drains its event queue itself (incrementally, not a full
        // rebuild), so edits made during a pause survive the stop.
        StopRecordCore();
    }
    private bool CanStopRecord() => State == AppState.Recording || State == AppState.Paused;

    [RelayCommand(CanExecute = nameof(CanRecord))]
    private void ToggleRecord()
    {
        if (State == AppState.Idle) StartRecord();
    }
    private bool CanRecord() => State == AppState.Idle;

    private void StartRecord()
    {
        if (State != AppState.Idle) return;
        try
        {
            var op = new Operation { Name = "录制 " + DateTime.Now.ToString("MM-dd HH:mm") };
            RecordingOperation = op;        // Record page shows only this; added to Operations on Stop
            SelectedOperation = op;          // so ShowOverlay binds the right collection during recording
            _recorder.Start();
            State = AppState.Recording;     // set before ShowRecordingOverlay: empty-steps overlay must show during recording
            ShowRecordingOverlay();          // show anchors + connectors (no handles) as you record
            Status = Loc.T("status.recordingStopHint");
        }
        catch (Win32Exception ex)
        {
            Status = Loc.T("status.recordFail", ex.Message);
        }
    }

    private void StopRecordCore()
    {
        _recorder.Stop();
        var op = RecordingOperation;
        var steps = op?.Steps;
        if (steps is null || steps.Count == 0)
        {
            State = AppState.Idle;
            Status = Loc.T("status.noCapture");
            return;
        }
        if (op is not null && !Operations.Contains(op)) Operations.Add(op); // publish to the Play page
        if (_overlays.ShowEdit(SelectedOperation?.Steps, RefreshEditedStep))
        {
            State = AppState.Editing;
            Status = Loc.T("status.recordedEdit", steps.Count);
        }
        else
        {
            State = AppState.Idle;
            Status = Loc.T("status.recordedNoEdit", steps.Count);
        }
    }

    /// <summary>从暂停态收尾录制以供保存：停止录制器、把操作发布到播放页(Operations)、隐藏 overlay、回空闲。
    /// 跳过 Editing/拖拽调整环节——需要拖拽改目标矩形时用 StopRecord。供 Save 在 Paused 下调用。</summary>
    private void FinalizeRecordingForSave()
    {
        _recorder.Stop();
        var op = RecordingOperation;
        if (op is not null && op.Steps.Count > 0 && !Operations.Contains(op)) Operations.Add(op);
        _overlays.Hide();
        State = AppState.Idle;
    }

    [RelayCommand(CanExecute = nameof(CanClearRecord))]
    private void Clear()
    {
        if (State == AppState.Paused) { _recorder.Stop(); _overlays.Hide(); State = AppState.Idle; }
        if (State == AppState.Editing) { _overlays.Hide(); State = AppState.Idle; }
        RecordingOperation = null; // discard current recording; saved ops in Operations keep their steps
        Status = Loc.T("status.cleared");
    }
    private bool CanClearRecord() => (State == AppState.Idle || State == AppState.Editing || State == AppState.Paused) && RecordingOperation is not null;

    [RelayCommand(CanExecute = nameof(CanDeleteRecordStep))]
    private void DeleteRecordStep(ActionStep? step)
    {
        var steps = RecordingOperation?.Steps;
        step ??= SelectedStep;
        if (step is null || steps is null) return;
        steps.Remove(step);
        if (ReferenceEquals(SelectedStep, step)) SelectedStep = null;
        Status = Loc.T("status.deletedNode", steps.Count);
        _overlays.Redraw();
    }
    private bool CanDeleteRecordStep(ActionStep? step)
    {
        step ??= SelectedStep;
        // 允许 Idle/Editing/Paused 删除锚点；录制中（Recording）不行——录制期列表尾部必须是捕获顺序，
        // 否则双击合并的 ReplaceLast 会改写到被用户挪动过的错误节点。
        return RecordingOperation is not null && step is not null
            && (State == AppState.Idle || State == AppState.Editing || State == AppState.Paused);
    }

    /// <summary>录制页节点上下移动的可用性：与删除同一规则——仅 Idle/Editing/Paused，录制中禁用。
    /// 录制期列表归录制器追加所有，用户编辑会破坏 ReplaceLast 所依赖的“尾部=捕获顺序”不变量。</summary>
    private bool CanEditRecordStep(ActionStep? step)
    {
        step ??= SelectedStep;
        return RecordingOperation is not null && step is not null
            && (State == AppState.Idle || State == AppState.Editing || State == AppState.Paused);
    }

    [RelayCommand(CanExecute = nameof(CanEditRecordStep))]
    private void MoveUpRecord(ActionStep? step)
    {
        var steps = RecordingOperation?.Steps;
        if (step is null || steps is null) return;
        int i = steps.IndexOf(step);
        if (i <= 0) return;
        (steps[i - 1], steps[i]) = (steps[i], steps[i - 1]);
        _overlays.Redraw();
    }

    [RelayCommand(CanExecute = nameof(CanEditRecordStep))]
    private void MoveDownRecord(ActionStep? step)
    {
        var steps = RecordingOperation?.Steps;
        if (step is null || steps is null) return;
        int i = steps.IndexOf(step);
        if (i < 0 || i >= steps.Count - 1) return;
        (steps[i + 1], steps[i]) = (steps[i], steps[i + 1]);
        _overlays.Redraw();
    }
}
